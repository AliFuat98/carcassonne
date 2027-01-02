using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using Steamworks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Yol
{
    /// Hosting, joining, leaving and the four-player limit.
    public class GameSession : MonoBehaviour
    {
        public const int MaxPlayers = 4;
        public const ushort Port = 7777;

        public static GameSession Instance { get; private set; }
        public static Car[] Cars { get; private set; } = System.Array.Empty<Car>();
        /// Shown on the title screen after a failed or lost connection.
        public static string LastMessage;

        public Transform[] SpawnPoints;
        public Camera Camera;
        public Transform TitleFocus;

        /// What the player is waiting for, or null.
        public string Busy { get; private set; }
        public bool Connecting => Busy != null;
        /// Playing in a Steam room rather than over the local network.
        public bool OnSteam => NetworkManager.Singleton && NetworkManager.Singleton.NetworkConfig.NetworkTransport is SteamTransport;
        /// Playtests replace the local network connection with this.
        public static System.Action<NetworkManager> TestTransport;
        public bool Playing => Player.Local;
        public bool IsHost => NetworkManager.Singleton && NetworkManager.Singleton.IsHost;
        bool leaving;
        /// Server only: client id -> player slot. Reserved on approval, before the player object exists,
        /// so friends who join at the same moment never share a spawn point.
        readonly Dictionary<ulong, int> slots = new();

        public static Vector3 SpawnPoint(int slot) => Instance.SpawnPoints[slot % Instance.SpawnPoints.Length].position;

        /// A free place to stand near the truck, wherever it is by now.
        public static Vector3 BesideTruck(int slot)
        {
            Instance.PlaceSpawns();
            return SpawnPoint(slot);
        }

        /// The places where people appear go along with the truck.
        public void PlaceSpawns()
        {
            var car = Cars[0];
            Land.Instance.Hold(car.transform.position, 20);
            var free = SaveGame.Around(car).ToList();
            for (int i = 0; i < SpawnPoints.Length && free.Count > 0; i++)
            {
                Vector3 p = free[i % free.Count], to = car.transform.position - p;
                SpawnPoints[i].SetPositionAndRotation(p + Vector3.up * .05f, Quaternion.Euler(0, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, 0));
            }
        }

        void Awake()
        {
            Instance = this;
            Cars = FindObjectsByType<Car>(FindObjectsSortMode.None);
            Application.targetFrameRate = 144;
            QualitySettings.vSyncCount = 1;
        }

        void Start()
        {
            var nm = NetworkManager.Singleton;
            nm.ConnectionApprovalCallback = Approve;
            nm.OnClientDisconnectCallback += OnDisconnect;
            Application.wantsToQuit += SaveFirst;
            SaveGame.Forget();
            SaveGame.Prepare(SaveGame.Read());
        }

        const float SaveSeconds = 30;
        float nextSave;

        /// Closing the window: the last moment when everything still exists.
        static bool SaveFirst()
        {
            SaveGame.Write(true);
            return true;
        }

        void OnDestroy()
        {
            Application.wantsToQuit -= SaveFirst;
            if (NetworkManager.Singleton) NetworkManager.Singleton.OnClientDisconnectCallback -= OnDisconnect;
        }

        void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            var nm = NetworkManager.Singleton;
            // An approved client stays pending until Netcode's next update, so both lists count as "still here".
            foreach (var gone in slots.Keys.Where(id => !nm.ConnectedClientsIds.Contains(id) && !nm.PendingClients.ContainsKey(id)).ToList())
                slots.Remove(gone);
            response.Approved = slots.Count < MaxPlayers;
            response.CreatePlayerObject = response.Approved;
            if (!response.Approved)
            {
                response.Reason = "Kamyon dolu: oyunda zaten 4 kişi var.";
                return;
            }
            int slot = Enumerable.Range(0, MaxPlayers).First(i => !slots.ContainsValue(i));
            slots[request.ClientNetworkId] = slot;
            // Whoever joins later finds the others where they are now.
            if ((Cars[0].transform.position - SpawnPoints[slot].position).sqrMagnitude > 64) PlaceSpawns();
            var p = SpawnPoints[slot];
            response.Position = p.position;
            response.Rotation = p.rotation;
        }

        public int SlotOf(ulong clientId) => slots[clientId];

        /// Open a Steam room, then host in it. save: the journey to continue, or null for a new one.
        public void HostSteam(SaveGame.Data save = null)
        {
            if (Connecting || leaving) return;
            LastMessage = null;
            Busy = "Oda açılıyor...";
            SteamRoom.Create(MaxPlayers, error =>
            {
                if (!this) return;
                if (error != null) { Fail(error); return; }
                UseSteam().Admit = SteamRoom.IsMember;
                SaveGame.Begin(save);
                if (!NetworkManager.Singleton.StartHost()) { Fail("Oyun kurulamadı. Steam'i yeniden başlatıp dene."); Leave(); }
            });
        }

        public void JoinSteam(CSteamID room)
        {
            if (Connecting) return;
            LastMessage = null;
            Busy = "Bağlanılıyor...";
            SteamRoom.Join(room, (host, error) =>
            {
                if (!this) return;
                if (error != null) { Fail(error); return; }
                UseSteam().Host = host;
                if (!NetworkManager.Singleton.StartClient()) { Fail("Bağlanılamadı. Steam'i yeniden başlatıp dene."); Leave(); }
            });
        }

        void Fail(string message)
        {
            Busy = null;
            LastMessage = message;
        }

        static SteamTransport UseSteam()
        {
            var nm = NetworkManager.Singleton;
            var t = nm.gameObject.AddComponent<SteamTransport>();
            nm.NetworkConfig.NetworkTransport = t;
            return t;
        }

        public bool HostLan(SaveGame.Data save = null)
        {
            if (leaving) return false; // the title already shows while the last game still closes
            LastMessage = null;
            UseLan("127.0.0.1");
            SaveGame.Begin(save);
            if (NetworkManager.Singleton.StartHost()) return true;
            LastMessage = $"Oyun kurulamadı. {Port} numaralı port başka bir programda açık olabilir.";
            Leave();
            return false;
        }

        public bool JoinLan(string address)
        {
            address = address.Trim();
            if (address.Length == 0) address = "127.0.0.1";
            if (!IPAddress.TryParse(address, out _))
            {
                LastMessage = "Bu bir IP adresi değil. Örnek: 192.168.1.20";
                return false;
            }
            LastMessage = null;
            UseLan(address);
            if (NetworkManager.Singleton.StartClient()) Busy = "Bağlanılıyor...";
            return Connecting;
        }

        static void UseLan(string address)
        {
            var nm = NetworkManager.Singleton;
            if (TestTransport != null) TestTransport(nm);
            else nm.GetComponent<UnityTransport>().SetConnectionData(address, Port, "0.0.0.0");
        }

        void OnDisconnect(ulong id)
        {
            var nm = NetworkManager.Singleton;
            if (nm.IsServer || leaving) return;
            LastMessage = !string.IsNullOrEmpty(nm.DisconnectReason) && nm.DisconnectReason.StartsWith("Kamyon") ? nm.DisconnectReason
                : Connecting && !Playing && OnSteam ? "Bağlanılamadı. Oyunu kuran kişi çıkmış olabilir."
                : Connecting && !Playing ? "Bağlanılamadı. IP adresini kontrol et ve oyunu kuran kişinin açık olduğundan emin ol."
                : "Bağlantı koptu.";
            Leave();
        }

        public void Leave()
        {
            if (!leaving) StartCoroutine(Reload());
        }

        /// Shut the network down and reload, so the next session starts from a clean scene.
        IEnumerator Reload()
        {
            leaving = true;
            SaveGame.Write(true);
            SteamRoom.Leave();
            var nm = NetworkManager.Singleton;
            nm.Shutdown();
            while (nm.ShutdownInProgress) yield return null;
            yield return null;
            Destroy(nm.gameObject);
            yield return null;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        void Update()
        {
            if (Playing) Busy = null;
            if (SteamRoom.Wanted.IsValid() && SteamRoom.Ready && !Connecting && !leaving)
            {
                // Accepted an invitation in Steam: leave the current game first, the reloaded scene then joins.
                if (Playing) Leave();
                else
                {
                    var room = SteamRoom.Wanted;
                    SteamRoom.Wanted = CSteamID.Nil;
                    JoinSteam(room);
                }
            }
            if (Playing)
            {
                if (nextSave == 0) nextSave = Time.unscaledTime + SaveSeconds;
                if (!IsHost || leaving || Time.unscaledTime < nextSave) return;
                nextSave = Time.unscaledTime + SaveSeconds;
                SaveGame.Write(false);
                return;
            }
            // title backdrop: slow orbit around the parked car
            float a = Time.unscaledTime * 4 + 200;
            Vector3 focus = TitleFocus.position + Vector3.up * 1.4f;
            Vector3 p = focus + Quaternion.Euler(0, a, 0) * new Vector3(0, 1.5f, -9.6f);
            Quaternion r = Quaternion.LookRotation(focus - p) * Quaternion.Euler(0, -14, 0);
            Camera.transform.SetPositionAndRotation(p, r);
        }

        public static string LanAddress()
        {
            try
            {
                using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, 0);
                s.Connect("10.255.255.255", 1); // UDP connect only selects a route, nothing is sent
                return ((IPEndPoint)s.LocalEndPoint).Address.ToString();
            }
            catch (SocketException) { return "bulunamadı"; }
        }
    }
}
