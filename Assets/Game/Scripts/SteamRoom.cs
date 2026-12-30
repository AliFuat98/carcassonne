using System;
using System.Collections.Generic;
using System.Linq;
using Steamworks;
using UnityEngine;

namespace Yol
{
    /// The Steam side of playing together: connecting to Steam, the room (a Steam lobby), invitations and friends.
    /// Lives outside the scene, so it survives the reload between two games.
    public class SteamRoom : MonoBehaviour
    {
        /// 480 is Valve's public test game. Put your own number here once Steamworks gives you one.
        public const uint AppId = 480;
        const string GameKey = "game", GameName = "yola-cik", HostKey = "host";

        public struct Friend { public CSteamID Id; public string Name; public bool Playing; }
        public struct Room { public CSteamID Id; public string Name; public bool Invited; }

        public static bool Ready { get; private set; }
        public static CSteamID Current { get; private set; }
        /// A room the player accepted in Steam itself. GameSession joins it as soon as it can.
        public static CSteamID Wanted;

        static readonly Dictionary<CSteamID, string> invitations = new();
        static Callback<LobbyInvite_t> invited;
        static Callback<GameLobbyJoinRequested_t> joinRequested;
        static CallResult<LobbyCreated_t> created;
        static CallResult<LobbyEnter_t> entered;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            Ready = false;
            Current = Wanted = CSteamID.Nil;
            invitations.Clear();
            var args = Environment.GetCommandLineArgs();
            if (args.Contains("-nosteam")) return;
            // Steam starts the game like this when a friend accepts an invitation while it is closed.
            int i = Array.IndexOf(args, "+connect_lobby");
            if (i >= 0 && i + 1 < args.Length && ulong.TryParse(args[i + 1], out ulong id)) Wanted = new CSteamID(id);
            DontDestroyOnLoad(new GameObject("SteamRoom", typeof(SteamRoom)));
            Connect();
        }

        /// Also callable later, for a player who opens Steam after the game.
        public static bool Connect()
        {
            if (Ready) return true;
            // Lets the exe run straight from its folder, without a steam_appid.txt beside it.
            Environment.SetEnvironmentVariable("SteamAppId", AppId.ToString());
            Environment.SetEnvironmentVariable("SteamGameId", AppId.ToString());
            var result = SteamAPI.InitEx(out string error);
            Ready = result == ESteamAPIInitResult.k_ESteamAPIInitResult_OK;
            if (!Ready)
            {
                Debug.Log($"[Steam] not available: {result} {error}");
                return false;
            }
            SteamNetworkingUtils.InitRelayNetworkAccess(); // measure relays now, so the first connection is quick
            invited = Callback<LobbyInvite_t>.Create(e =>
            {
                if (new CGameID(e.m_ulGameID).AppID().m_AppId != AppId) return;
                invitations[new CSteamID(e.m_ulSteamIDLobby)] = SteamFriends.GetFriendPersonaName(new CSteamID(e.m_ulSteamIDUser));
            });
            joinRequested = Callback<GameLobbyJoinRequested_t>.Create(e => Wanted = e.m_steamIDLobby);
            created = CallResult<LobbyCreated_t>.Create();
            entered = CallResult<LobbyEnter_t>.Create();
            return true;
        }

        void Update()
        {
            if (Ready) SteamAPI.RunCallbacks();
        }

        void OnDestroy()
        {
            if (!Ready) return;
            Leave();
            Ready = false;
            invited.Dispose();
            joinRequested.Dispose();
            created.Dispose();
            entered.Dispose();
            SteamAPI.Shutdown();
        }

        /// Opens a room that friends can see and join. done gets null, or what went wrong.
        public static void Create(int size, Action<string> done)
        {
            created.Set(SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, size), (e, failed) =>
            {
                if (failed || e.m_eResult != EResult.k_EResultOK)
                {
                    Debug.Log($"[Steam] room not created: {e.m_eResult}");
                    done("Steam odası açılamadı. İnternet bağlantını kontrol edip yeniden dene.");
                    return;
                }
                Current = new CSteamID(e.m_ulSteamIDLobby);
                SteamMatchmaking.SetLobbyData(Current, GameKey, GameName);
                SteamMatchmaking.SetLobbyData(Current, HostKey, SteamUser.GetSteamID().ToString());
                done(null);
            });
        }

        /// Enters a room. done gets the host's Steam ID, or what went wrong.
        public static void Join(CSteamID room, Action<CSteamID, string> done)
        {
            invitations.Remove(room);
            entered.Set(SteamMatchmaking.JoinLobby(room), (e, failed) =>
            {
                var answer = (EChatRoomEnterResponse)e.m_EChatRoomEnterResponse;
                if (failed || answer != EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
                {
                    Debug.Log($"[Steam] room not entered: {answer}");
                    done(default, failed ? "Steam yanıt vermedi. İnternet bağlantını kontrol edip yeniden dene."
                        : answer == EChatRoomEnterResponse.k_EChatRoomEnterResponseFull ? "Araba dolu: oyunda zaten 4 kişi var."
                        : answer == EChatRoomEnterResponse.k_EChatRoomEnterResponseDoesntExist ? "Bu oyun artık açık değil."
                        : "Odaya girilemedi. Arkadaşından yeni bir davet iste.");
                    return;
                }
                Current = room;
                // The test number is shared with other games, and Steam gives the room to a guest if the host quits.
                var host = SteamMatchmaking.GetLobbyOwner(room);
                bool ours = SteamMatchmaking.GetLobbyData(room, GameKey) == GameName;
                if (ours && host != SteamUser.GetSteamID() && SteamMatchmaking.GetLobbyData(room, HostKey) == host.ToString()) { done(host, null); return; }
                Leave();
                done(default, ours ? "Bu oyun artık açık değil." : "Bu oda başka bir oyuna ait.");
            });
        }

        public static void Leave()
        {
            if (Ready && Current.IsValid()) SteamMatchmaking.LeaveLobby(Current);
            Current = CSteamID.Nil;
        }

        public static bool IsMember(CSteamID user)
        {
            for (int i = SteamMatchmaking.GetNumLobbyMembers(Current) - 1; i >= 0; i--)
                if (SteamMatchmaking.GetLobbyMemberByIndex(Current, i) == user) return true;
            return false;
        }

        public static bool Invite(CSteamID friend) => Current.IsValid() && SteamMatchmaking.InviteUserToLobby(Current, friend);

        /// Friends who are online and not in the room yet; those with the game open come first.
        public static List<Friend> Friends()
        {
            var list = new List<Friend>();
            foreach (var id in FriendIds())
            {
                if (SteamFriends.GetFriendPersonaState(id) == EPersonaState.k_EPersonaStateOffline || IsMember(id)) continue;
                list.Add(new Friend { Id = id, Name = SteamFriends.GetFriendPersonaName(id), Playing = InGame(id, out _) });
            }
            return list.OrderByDescending(f => f.Playing).ThenBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// Games to join: invitations first, then friends who are in a room now.
        public static List<Room> Rooms()
        {
            var rooms = invitations.Select(i => new Room { Id = i.Key, Name = i.Value, Invited = true }).ToList();
            foreach (var id in FriendIds())
                if (InGame(id, out var room) && room.IsValid() && rooms.All(r => r.Id != room))
                    rooms.Add(new Room { Id = room, Name = SteamFriends.GetFriendPersonaName(id) });
            return rooms;
        }

        static IEnumerable<CSteamID> FriendIds()
        {
            int n = SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagImmediate);
            for (int i = 0; i < n; i++) yield return SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagImmediate);
        }

        static bool InGame(CSteamID friend, out CSteamID room)
        {
            bool playing = SteamFriends.GetFriendGamePlayed(friend, out var info) && info.m_gameID.AppID().m_AppId == AppId;
            room = playing ? info.m_steamIDLobby : CSteamID.Nil;
            return playing;
        }
    }
}
