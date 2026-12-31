using System;
using System.Collections.Generic;
using System.Linq;
using Steamworks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace Yol
{
    /// Title screen, in-game HUD and pause panel.
    [RequireComponent(typeof(UIDocument))]
    public class Hud : MonoBehaviour
    {
        const float ListInterval = 1, HeavyLoad = 150;

        VisualElement title, hud, pause, prompt, speedBox, crosshair, steamMenu, lanMenu, rumbleRow;
        ScrollView rooms, friends;
        Label noRooms, message, promptText, speed, hints, lan, count, key;
        TextField address;
        Button host, join, mode, resume;
        bool paused, inMenu;
        Car noFuel;
        float nextList;
        readonly HashSet<CSteamID> called = new();
        /// Remembered between games. Without Steam only the local network works.
        static bool? lanChoice;
        public Texture2D[] Icons;
        public Volume Post;

        class SlotView { public VisualElement Box, Icon; public Label Key, Amount; }
        readonly SlotView[] slots = new SlotView[Inventory.MaxSlots + 1]; // the last one shows both hands
        VisualElement progress, progressFill, food, water, bladder, fuel, down;
        Label held, downText, toast, carState, money;
        VisualElement balance, ball, driveOnly;
        Vignette vignette;
        static string note;
        static float noteUntil;

        /// Short message for the local player.
        public static void Notify(string text)
        {
            note = text;
            noteUntil = Time.unscaledTime + 5;
        }

        static bool Lan { get => lanChoice ?? !SteamRoom.Ready; set => lanChoice = value; }

        void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            title = root.Q("title"); hud = root.Q("hud"); pause = root.Q("pause");
            prompt = root.Q("prompt"); key = root.Q<Label>("promptKey"); promptText = root.Q<Label>("promptText"); crosshair = root.Q("crosshair");
            speedBox = root.Q("speedBox"); speed = root.Q<Label>("speed"); hints = root.Q<Label>("hints");
            message = root.Q<Label>("message"); lan = root.Q<Label>("lan"); count = root.Q<Label>("count");
            address = root.Q<TextField>("address"); host = root.Q<Button>("host"); join = root.Q<Button>("join");
            progress = root.Q("progress"); progressFill = root.Q("progressFill"); held = root.Q<Label>("held"); toast = root.Q<Label>("toast");
            food = root.Q("food"); water = root.Q("water"); bladder = root.Q("bladder"); fuel = root.Q("fuel");
            carState = root.Q<Label>("carState");
            money = root.Q<Label>("money"); balance = root.Q("balance"); ball = root.Q("ball"); driveOnly = root.Q("driveOnly");
            down = root.Q("down"); downText = root.Q<Label>("downText");
            if (Post) Post.profile.TryGet(out vignette); // a copy, so the asset stays untouched
            for (int i = 0; i < slots.Length; i++) slots[i] = MakeSlot(root.Q("slots"), i);
            note = null;
            address.value = PlayerPrefs.GetString("yol.address", "127.0.0.1");
            steamMenu = root.Q("steamMenu"); lanMenu = root.Q("lanMenu"); mode = root.Q<Button>("mode");
            rooms = root.Q<ScrollView>("rooms"); friends = root.Q<ScrollView>("friends"); noRooms = root.Q<Label>("noRooms");
            if (!SteamRoom.Ready) GameSession.LastMessage ??= "Steam kapalı. Başka evdeki arkadaşlarınla oynamak için Steam'i aç, sonra \"Steam ile oyna\"ya bas.";
            host.clicked += () => { if (Lan) GameSession.Instance.HostLan(); else GameSession.Instance.HostSteam(); };
            mode.clicked += SwitchMode;
            join.clicked += Join;
            address.RegisterCallback<NavigationSubmitEvent>(_ => Join(), TrickleDown.TrickleDown);
            root.Q<Button>("quit").clicked += Application.Quit;
            resume = root.Q<Button>("resume");
            resume.clicked += () => SetPaused(false);
            rumbleRow = root.Q("rumbleRow");
            Bind(root.Q<Slider>("rumble"), root.Q<Label>("rumbleValue"), Options.Rumble, v => Options.Rumble = v);
            Bind(root.Q<Slider>("volume"), root.Q<Label>("volumeValue"), Options.Volume, v => Options.Volume = v);
            Bind(root.Q<Slider>("motion"), root.Q<Label>("motionValue"), Options.Motion, v => Options.Motion = v);
            root.Q<Button>("leave").clicked += () => GameSession.Instance.Leave();
        }

        static void Bind(Slider slider, Label value, float now, Action<float> set)
        {
            void Write(float percent) => value.text = percent < .5f ? "Kapalı" : $"%{percent:0}";
            slider.SetValueWithoutNotify(now * 100);
            Write(now * 100);
            slider.RegisterValueChangedCallback(e => { set(e.newValue / 100); Write(e.newValue); });
        }

        static SlotView MakeSlot(VisualElement row, int i)
        {
            var v = new SlotView { Box = new VisualElement(), Icon = new VisualElement(), Key = new Label(i < Inventory.MaxSlots ? (i + 1).ToString() : ""), Amount = new Label() };
            v.Box.AddToClassList("slot");
            v.Box.EnableInClassList("slot--hands", i == Inventory.MaxSlots);
            v.Icon.AddToClassList("slot__icon");
            v.Key.AddToClassList("slot__key");
            v.Amount.AddToClassList("slot__amount");
            v.Box.Add(v.Icon);
            v.Box.Add(v.Key);
            v.Box.Add(v.Amount);
            row.Add(v.Box);
            return v;
        }

        void ShowBag(Inventory bag)
        {
            var now = bag.Held;
            int count = bag.SlotCount;
            for (int i = 0; i < slots.Length; i++)
            {
                bool hands = i == Inventory.MaxSlots;
                var it = hands ? bag.Hands : i < count ? bag.Slot(i) : null;
                var v = slots[i];
                Show(v.Box, hands ? it : i < count);
                v.Box.EnableInClassList("slot--on", hands || i == bag.Selected && !bag.Hands);
                v.Icon.style.backgroundImage = it ? new StyleBackground(Icons[(int)it.Kind]) : new StyleBackground(StyleKeyword.None);
                v.Amount.text = !it ? "" : it.Info.Goods ? $"%{it.Amount * 100:0}" : it.Info.Full == 1 ? "" : $"{it.Amount:0}{it.Info.Unit}";
            }
            Show(held, now);
            if (!now) return;
            string empty = now.Info.Edible && now.Amount <= 0 ? " (boş)" : "";
            held.text = now.Name + empty + (bag.UseText != null ? $"   {GameInput.Name("Sol tık", "B")} {bag.UseText}" : "") + $"   {GameInput.Name("G", "Aşağı ok")} at";
        }

        /// What E would do, or how to start the car while the driver looks at nothing in particular.
        void ShowPrompt(Player p)
        {
            string text = p.Prompt, button = GameInput.Name("E", "X");
            bool usable = p.PromptUsable;
            if (p.LiftText != null) text += $"   {GameInput.Name("Sol tık", "B")} {p.LiftText}";
            if (p.StrapText != null) text += $"   {GameInput.Name("F", "Y")} {p.StrapText}";
            if (text == null && p.SeatIndex == 0 && !p.Down && p.Car.Motor == EngineState.Off)
                (text, usable, button) = p.Car.Fuel > 0 ? ("Motoru çalıştır", true, GameInput.Name("F", "Y")) : ("Benzin yok", false, null);
            Show(prompt, text != null);
            Show(key, usable);
            if (text == null) return;
            promptText.text = text;
            key.text = button;
        }

        /// A gamepad needs a button to start from, and must not press a hidden one while playing.
        void FocusMenu(bool menu, Button first)
        {
            var focus = title.focusController;
            if (menu && GameInput.UsingPad && (!inMenu || focus.focusedElement == null)) first.Focus();
            else if (!menu && focus.focusedElement is VisualElement e) e.Blur();
            inMenu = menu;
        }

        static string Hints(Player p)
        {
            bool pad = GameInput.UsingPad;
            string N(string name) => GameInput.Name(null, name);
            if (p.Bed)
                return p.Rider.Holding ? pad ? $"{N("X")} basılı tut   Sağ çubukla yükü geri it" : "E basılı tut   Fareyle yükü geri it"
                    : pad ? $"{N("X")} basılı: yükü tut   {N("B")} kaldır   {N("Y")} kayış" : $"E basılı: yükü tut   Sol tık kaldır   F kayış ({p.Bed.Cargo.FreeStraps} boşta)";
            if (!p.Car)
                return pad ? $"Sol çubuk yürü   Çubuğa bas koş   {N("LB")} {N("RB")} eşya seç" + (p.Inventory.Bag ? "   Sol ok çantayı bırak" : "")
                    : p.Inventory.Bag ? "WASD yürü   Shift koş   1-6 eşya seç   B çantayı bırak   Esc menü" : "WASD yürü   Shift koş   1-2 eşya seç   Esc menü";
            if (p.SeatIndex != 0) return $"İnmek için kapıyı aç, dışarı bak ve {(pad ? N("X") + " tuşuna" : "E'ye")} bas";
            return pad ? $"{N("RT")} gaz   {N("LT")} fren / geri   {N("A")} el freni   {N("Y")} motor   Yukarı ok düzelt"
                : "W gaz   S fren / geri   A D direksiyon   Boşluk el freni   F motor   R düzelt";
        }

        static void Bar(VisualElement e, float percent, bool urgent)
        {
            e.style.width = Length.Percent(Mathf.Clamp(percent, 0, 100));
            e.EnableInClassList("need__fill--urgent", urgent);
        }

        void ShowNeeds(Needs n)
        {
            bool blink = Mathf.Repeat(Time.unscaledTime, .8f) < .4f;
            Bar(food, n.Food, n.Food < Needs.Low && blink);
            Bar(water, n.Water, n.Water < Needs.Low && blink);
            Bar(bladder, n.Bladder, n.Bladder > Needs.Urgent && blink);
            Show(down, n.Down);
            if (n.Down)
            {
                bool help = Player.All.Exists(p => !p.Down);
                downText.text = (help ? "Bir arkadaşın seni ilk yardım çantasıyla kaldırabilir." : "Yardım edecek kimse yok.") + $"\n{Mathf.CeilToInt(n.SecondsLeft)} saniye sonra benzinlikte uyanacaksın.";
            }
            float weak = n.Down ? 1 : Mathf.Clamp01(1 - Mathf.Min(n.Food, n.Water) / 18);
            if (vignette) vignette.intensity.value = Mathf.Lerp(.2f, .58f, weak * (n.Down ? 1 : .85f + .15f * Mathf.Sin(Time.time * 3)));
        }

        void Join()
        {
            if (GameSession.Instance.Connecting) return;
            PlayerPrefs.SetString("yol.address", address.value);
            GameSession.Instance.JoinLan(address.value);
        }

        void SwitchMode()
        {
            GameSession.LastMessage = null;
            if (!Lan) Lan = true;
            else if (SteamRoom.Connect()) Lan = false;
            else GameSession.LastMessage = "Steam'e bağlanılamadı. Steam'i açıp hesabına gir, sonra yeniden dene.";
            nextList = 0;
        }

        public void SetPaused(bool on)
        {
            paused = on;
            if (!on) return;
            called.Clear();
            nextList = 0;
            if (!GameSession.Instance.OnSteam) lan.text = GameSession.Instance.IsHost ? $"Arkadaşların şu adrese katılsın: {GameSession.LanAddress()}" : "Oyunu kuran kişiye bağlısın.";
        }

        void Update()
        {
            var s = GameSession.Instance;
            var p = Player.Local;
            bool playing = p;
            if (!playing) paused = false;
            else if (GameInput.MenuPressed) SetPaused(!paused);
            else if (paused && GameInput.BackPressed) SetPaused(false);
            GameInput.Watch();
            FocusMenu(!playing || paused, playing ? resume : host);
            Show(rumbleRow, Gamepad.current != null);

            var wanted = playing && !paused ? CursorLockMode.Locked : CursorLockMode.None;
            if (GameInput.Override != null) wanted = CursorLockMode.None;
            if (UnityEngine.Cursor.lockState != wanted) UnityEngine.Cursor.lockState = wanted;
            UnityEngine.Cursor.visible = wanted == CursorLockMode.None;

            Show(title, !playing);
            Show(hud, playing);
            Show(pause, paused);
            Show(friends, s.OnSteam);
            if (Time.unscaledTime >= nextList && SteamRoom.Ready)
            {
                nextList = Time.unscaledTime + ListInterval;
                if (paused && s.OnSteam) ListFriends();
                else if (!playing && !Lan) ListRooms();
            }
            if (!playing)
            {
                Show(steamMenu, !Lan);
                Show(lanMenu, Lan);
                mode.text = Lan ? "Steam ile oyna" : "Aynı ağda oyna";
                mode.SetEnabled(!s.Connecting);
                rooms.SetEnabled(!s.Connecting);
                host.SetEnabled(!s.Connecting);
                join.SetEnabled(!s.Connecting);
                message.text = s.Busy ?? GameSession.LastMessage ?? "";
                return;
            }

            count.text = $"{Player.All.Count} / {GameSession.MaxPlayers} kişi";
            ShowPrompt(p);
            crosshair.EnableInClassList("crosshair--active", p.PromptUsable);
            Show(progress, p.Progress > 0);
            progressFill.style.width = Length.Percent(p.Progress * 100);
            ShowBag(p.Inventory);
            ShowNeeds(p.Needs);
            Show(toast, note != null && Time.unscaledTime < noteUntil);
            toast.text = note;
            money.text = $"Kasa: {Trade.Instance.Money} lira";
            ShowBalance(p);
            Show(speedBox, p.Ride);
            Show(driveOnly, p.Car);
            if (p.Car)
            {
                speed.text = Mathf.RoundToInt(Mathf.Abs(p.Car.ForwardSpeed) * 3.6f).ToString();
                float full = p.Car.Fuel / p.Car.Tank * 100;
                Bar(fuel, full, full < 15 && Mathf.Repeat(Time.unscaledTime, .8f) < .4f);
                if (p.Car.Fuel <= 0 && noFuel != p.Car) Notify("Benzin bitti. Dolaptaki bidonu kullan ya da benzinlikten doldur.");
                noFuel = p.Car.Fuel <= 0 ? p.Car : null;
            }
            string trouble = p.Ride ? Trouble(p.Ride) : null;
            Show(carState, trouble != null);
            Show(speedBox, p.Car || trouble != null);
            carState.text = trouble;
            hints.text = Hints(p);
        }

        /// What is wrong with the car, one line each, or null.
        static string Trouble(Car car)
        {
            var d = car.Damage;
            var lines = new List<string>();
            if (car.JackedWheel >= 0) lines.Add("Kamyon krikoda");
            for (int i = 0; i < Car.WheelCount; i++)
                if (!d.Mounted(i)) lines.Add($"{CarDamage.WheelNames[i]} teker sökülü");
                else if (d.Flat(i)) lines.Add($"{CarDamage.WheelNames[i]} lastik patlak");
                else if (d.Tyre(i) < .35f) lines.Add($"{CarDamage.WheelNames[i]} lastik yıpranmış");
            if (d.Engine < .9f) lines.Add($"Motor %{d.Engine * 100:0}");
            if (Mathf.Abs(d.Pull) > .15f) lines.Add(d.Pull > 0 ? "Direksiyon sağa çekiyor" : "Direksiyon sola çekiyor");
            if (car.Fuel > 0 && car.Fuel < car.LastLitres) lines.Add("Benzin bitmek üzere");
            if (car.Load.Extra >= HeavyLoad) lines.Add($"Yük +{car.Load.Extra:0} kg");
            int goods = car.Cargo.Count;
            if (goods > 0) lines.Add($"Kasada {goods} mal, en kötüsü %{car.Cargo.Worst * 100:0}");
            return lines.Count > 0 ? string.Join("\n", lines) : null;
        }

        /// While holding goods: the ball is how far they have got away. Keep it in the middle.
        void ShowBalance(Player p)
        {
            var it = p.Rider.Holding;
            Show(balance, it);
            if (!it) return;
            // Turned to the view: up is away from the player.
            float yaw = p.ViewYaw;
            Vector3 lean = Quaternion.Euler(0, -yaw, 0) * new Vector3(p.Rider.Lean.x, 0, p.Rider.Lean.y);
            const float room = 62;
            ball.style.translate = new Translate(lean.x * room, -lean.z * room);
            float far = p.Rider.Lean.magnitude;
            ball.EnableInClassList("balance__ball--far", far > .65f);
            balance.EnableInClassList("balance--far", far > .65f);
        }

        void ListRooms()
        {
            var open = SteamRoom.Rooms();
            Show(noRooms, open.Count == 0);
            Fill(rooms, open.Select(r => (r.Id, r.Name, r.Invited ? "Seni çağırıyor" : "Oyunda", "Katıl", true, (Action)(() => GameSession.Instance.JoinSteam(r.Id)))));
        }

        void ListFriends()
        {
            bool full = Player.All.Count >= GameSession.MaxPlayers;
            var online = full ? new List<SteamRoom.Friend>() : SteamRoom.Friends();
            lan.text = full ? "Kamyon dolu." : online.Count > 0 ? "Arkadaşlarını çağır. Davet ettiğin kişinin oyunu açık olmalı." : "Çevrimiçi Steam arkadaşın yok.";
            Fill(friends, online.Select(f => (f.Id, f.Name, f.Playing ? "Oyunu açık" : "Çevrimiçi", called.Contains(f.Id) ? "Çağrıldı" : "Davet et", !called.Contains(f.Id), (Action)(() =>
            {
                if (SteamRoom.Invite(f.Id)) called.Add(f.Id);
                nextList = 0;
            }))));
        }

        /// Rebuilds a list only when it changed, so buttons keep their focus and the list its scroll position.
        public static void Fill(ScrollView list, IEnumerable<(CSteamID id, string name, string note, string action, bool enabled, Action click)> rows)
        {
            var all = rows.ToList();
            string state = string.Join("\n", all.Select(r => $"{r.id}\t{r.name}\t{r.note}\t{r.action}"));
            if ((string)list.userData == state) return;
            list.userData = state;
            list.Clear();
            foreach (var r in all)
            {
                var row = new VisualElement();
                row.AddToClassList("friend");
                var names = new VisualElement();
                names.AddToClassList("friend__names");
                // Steam names are free text, so they must not be read as formatting.
                var name = new Label(r.name) { enableRichText = false, parseEscapeSequences = false };
                name.AddToClassList("friend__name");
                var note = new Label(r.note);
                note.AddToClassList("friend__note");
                names.Add(name);
                names.Add(note);
                var button = new Button(r.click) { text = r.action };
                button.AddToClassList("button");
                button.AddToClassList("button--small");
                button.SetEnabled(r.enabled);
                row.Add(names);
                row.Add(button);
                list.Add(row);
            }
        }

        static void Show(VisualElement e, bool on) => e.EnableInClassList("hidden", !on);
    }
}
