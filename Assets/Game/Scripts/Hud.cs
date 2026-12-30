using System;
using System.Collections.Generic;
using System.Linq;
using Steamworks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Yol
{
    /// Title screen, in-game HUD and pause panel.
    [RequireComponent(typeof(UIDocument))]
    public class Hud : MonoBehaviour
    {
        const float ListInterval = 1;

        VisualElement title, hud, pause, prompt, speedBox, crosshair, key, steamMenu, lanMenu;
        ScrollView rooms, friends;
        Label noRooms, message, promptText, speed, hints, lan, count;
        TextField address;
        Button host, join, mode;
        bool paused;
        float nextList;
        readonly HashSet<CSteamID> called = new();
        /// Remembered between games. Without Steam only the local network works.
        static bool? lanChoice;
        static bool Lan { get => lanChoice ?? !SteamRoom.Ready; set => lanChoice = value; }

        void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            title = root.Q("title"); hud = root.Q("hud"); pause = root.Q("pause");
            prompt = root.Q("prompt"); key = root.Q("promptKey"); promptText = root.Q<Label>("promptText"); crosshair = root.Q("crosshair");
            speedBox = root.Q("speedBox"); speed = root.Q<Label>("speed"); hints = root.Q<Label>("hints");
            message = root.Q<Label>("message"); lan = root.Q<Label>("lan"); count = root.Q<Label>("count");
            address = root.Q<TextField>("address"); host = root.Q<Button>("host"); join = root.Q<Button>("join");
            address.value = PlayerPrefs.GetString("yol.address", "127.0.0.1");
            steamMenu = root.Q("steamMenu"); lanMenu = root.Q("lanMenu"); mode = root.Q<Button>("mode");
            rooms = root.Q<ScrollView>("rooms"); friends = root.Q<ScrollView>("friends"); noRooms = root.Q<Label>("noRooms");
            if (!SteamRoom.Ready) GameSession.LastMessage ??= "Steam kapalı. Başka evdeki arkadaşlarınla oynamak için Steam'i aç, sonra \"Steam ile oyna\"ya bas.";
            host.clicked += () => { if (Lan) GameSession.Instance.HostLan(); else GameSession.Instance.HostSteam(); };
            mode.clicked += SwitchMode;
            join.clicked += Join;
            address.RegisterCallback<NavigationSubmitEvent>(_ => Join(), TrickleDown.TrickleDown);
            root.Q<Button>("quit").clicked += Application.Quit;
            root.Q<Button>("resume").clicked += () => SetPaused(false);
            root.Q<Button>("leave").clicked += () => GameSession.Instance.Leave();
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
            else if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) SetPaused(!paused);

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
            Show(prompt, p.Prompt != null);
            if (p.Prompt != null) promptText.text = p.Prompt;
            Show(key, p.PromptUsable);
            crosshair.EnableInClassList("crosshair--active", p.PromptUsable);
            Show(speedBox, p.Car);
            if (p.Car) speed.text = Mathf.RoundToInt(Mathf.Abs(p.Car.ForwardSpeed) * 3.6f).ToString();
            hints.text = !p.Car ? "WASD yürü   Shift koş   Boşluk zıpla   Esc menü"
                : p.SeatIndex == 0 ? "W gaz   S fren / geri   A D direksiyon   Boşluk el freni   R düzelt"
                : "İnmek için kapıyı aç, dışarı bak ve E'ye bas";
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
            lan.text = full ? "Araba dolu." : online.Count > 0 ? "Arkadaşlarını çağır. Davet ettiğin kişinin oyunu açık olmalı." : "Çevrimiçi Steam arkadaşın yok.";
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
