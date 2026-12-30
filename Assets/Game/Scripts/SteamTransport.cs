using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Steamworks;
using Unity.Netcode;
using UnityEngine;

namespace Yol
{
    /// Carries Netcode's packets over Steam. Players connect by Steam ID; Valve's relays carry the traffic,
    /// so nobody opens ports or sees another player's IP address. SteamRoom must be ready first.
    public class SteamTransport : NetworkTransport
    {
        const float AdmitTimeout = 8;

        class Link
        {
            public HSteamNetConnection Handle;
            public CSteamID User;
            public ulong Id;
            public bool Accepted, Connected, Reported, Closed;
            public long LastUnreliable;
            public float Since;
        }

        /// Client: whose game to join.
        public CSteamID Host;
        /// Server: who may connect. Asked again for a few seconds, because a friend's connection can
        /// arrive before Steam tells us that the friend is in the room.
        public Func<CSteamID, bool> Admit;
        /// Playtests on one computer have one Steam account, so they connect to this local port instead.
        public ushort TestPort;

        readonly List<Link> links = new();
        readonly IntPtr[] incoming = new IntPtr[1];
        byte[] buffer = new byte[4096];
        Callback<SteamNetConnectionStatusChangedCallback_t> statusChanged;
        HSteamListenSocket socket;
        bool server;

        public override ulong ServerClientId => 0;
        public override bool IsSupported => SteamRoom.Ready;

        public override void Initialize(NetworkManager networkManager = null) { }

        public override bool StartServer()
        {
            if (!SteamRoom.Ready) return false;
            Listen();
            server = true;
            if (TestPort != 0)
            {
                var local = LocalAddress();
                socket = SteamNetworkingSockets.CreateListenSocketIP(ref local, 0, null);
            }
            else socket = SteamNetworkingSockets.CreateListenSocketP2P(0, 0, null);
            return socket != HSteamListenSocket.Invalid;
        }

        public override bool StartClient()
        {
            if (!SteamRoom.Ready) return false;
            Listen();
            server = false;
            HSteamNetConnection handle;
            if (TestPort != 0)
            {
                var local = LocalAddress();
                handle = SteamNetworkingSockets.ConnectByIPAddress(ref local, 0, null);
            }
            else
            {
                var identity = new SteamNetworkingIdentity();
                identity.SetSteamID(Host);
                // The first connection after launch also waits for Steam to pick a relay.
                var patience = new SteamNetworkingConfigValue_t
                {
                    m_eValue = ESteamNetworkingConfigValue.k_ESteamNetworkingConfig_TimeoutInitial,
                    m_eDataType = ESteamNetworkingConfigDataType.k_ESteamNetworkingConfig_Int32
                };
                patience.m_val.m_int32 = 20000;
                handle = SteamNetworkingSockets.ConnectP2P(ref identity, 0, 1, new[] { patience });
            }
            if (handle == HSteamNetConnection.Invalid) return false;
            links.Add(new Link { Handle = handle, User = Host, Id = ServerClientId, Accepted = true });
            return true;
        }

        void Listen()
        {
            links.Clear();
            statusChanged ??= Callback<SteamNetConnectionStatusChangedCallback_t>.Create(OnStatusChanged);
        }

        SteamNetworkingIPAddr LocalAddress()
        {
            var a = new SteamNetworkingIPAddr();
            a.SetIPv4(0x7f000001, TestPort);
            return a;
        }

        void OnStatusChanged(SteamNetConnectionStatusChangedCallback_t e)
        {
            var link = links.Find(l => l.Handle == e.m_hConn);
            switch (e.m_info.m_eState)
            {
                case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connecting:
                    if (!server || link != null || e.m_info.m_hListenSocket != socket) return;
                    links.Add(new Link { Handle = e.m_hConn, User = e.m_info.m_identityRemote.GetSteamID(), Id = e.m_hConn.m_HSteamNetConnection, Since = Time.realtimeSinceStartup });
                    break;
                case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected:
                    if (link != null) link.Connected = true;
                    break;
                case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ClosedByPeer:
                case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ProblemDetectedLocally:
                    if (link == null) return;
                    link.Closed = true;
                    Debug.Log($"[Steam] connection ended: {e.m_info.m_eState}, reason {e.m_info.m_eEndReason} {e.m_info.m_szEndDebug}");
                    break;
            }
        }

        public override NetworkEvent PollEvent(out ulong clientId, out ArraySegment<byte> payload, out float receiveTime)
        {
            clientId = 0;
            payload = default;
            receiveTime = Time.realtimeSinceStartup;
            if (!SteamRoom.Ready) return NetworkEvent.Nothing;
            for (int i = 0; i < links.Count; i++)
            {
                var l = links[i];
                clientId = l.Id;
                if (!l.Accepted && !l.Closed) TryAccept(l);
                if (l.Connected && !l.Reported)
                {
                    l.Reported = true;
                    return NetworkEvent.Connect;
                }
                // Read everything before reporting the end: the last message says why the host closed the door.
                if (l.Reported && Receive(l, out payload)) return NetworkEvent.Data;
                if (!l.Closed) continue;
                Close(l);
                links.RemoveAt(i--);
                if (!l.Reported && server) continue;
                SetDisconnectEvent(DisconnectEvents.Disconnected);
                return NetworkEvent.Disconnect;
            }
            clientId = 0;
            return NetworkEvent.Nothing;
        }

        void TryAccept(Link l)
        {
            if (TestPort == 0 && !Admit(l.User))
            {
                if (Time.realtimeSinceStartup - l.Since > AdmitTimeout) l.Closed = true;
                return;
            }
            // Someone back after a crash replaces their old connection instead of waiting for its timeout.
            if (TestPort == 0) foreach (var old in links) if (old != l && old.User == l.User) old.Closed = true;
            l.Accepted = true;
            if (SteamNetworkingSockets.AcceptConnection(l.Handle) != EResult.k_EResultOK) l.Closed = true;
        }

        bool Receive(Link l, out ArraySegment<byte> payload)
        {
            payload = default;
            while (SteamNetworkingSockets.ReceiveMessagesOnConnection(l.Handle, incoming, 1) > 0)
            {
                var m = Marshal.PtrToStructure<SteamNetworkingMessage_t>(incoming[0]);
                bool late = false;
                if ((m.m_nFlags & Constants.k_nSteamNetworkingSend_Reliable) == 0)
                {
                    // Steam may deliver unreliable messages out of order; Netcode expects late ones to be dropped.
                    late = m.m_nMessageNumber <= l.LastUnreliable;
                    if (!late) l.LastUnreliable = m.m_nMessageNumber;
                }
                if (!late)
                {
                    if (buffer.Length < m.m_cbSize) buffer = new byte[Mathf.NextPowerOfTwo(m.m_cbSize)];
                    Marshal.Copy(m.m_pData, buffer, 0, m.m_cbSize);
                    payload = new ArraySegment<byte>(buffer, 0, m.m_cbSize); // Netcode copies it before the next poll
                }
                SteamNetworkingMessage_t.Release(incoming[0]);
                if (!late) return true;
            }
            return false;
        }

        public override void Send(ulong clientId, ArraySegment<byte> payload, NetworkDelivery delivery)
        {
            var l = Find(clientId);
            if (l == null || l.Closed || !SteamRoom.Ready) return;
            // Netcode already groups its messages, so Steam should not wait for more.
            int flags = delivery is NetworkDelivery.Unreliable or NetworkDelivery.UnreliableSequenced
                ? Constants.k_nSteamNetworkingSend_UnreliableNoNagle : Constants.k_nSteamNetworkingSend_ReliableNoNagle;
            var pin = GCHandle.Alloc(payload.Array, GCHandleType.Pinned);
            var result = SteamNetworkingSockets.SendMessageToConnection(l.Handle, pin.AddrOfPinnedObject() + payload.Offset, (uint)payload.Count, flags, out _);
            pin.Free();
            // A connection that is just closing reports itself through OnStatusChanged.
            if (result != EResult.k_EResultOK && result != EResult.k_EResultNoConnection && result != EResult.k_EResultInvalidState)
                Debug.LogError($"[Steam] {payload.Count} bytes ({delivery}) not sent: {result}");
        }

        /// Netcode sets its clock by this.
        public override ulong GetCurrentRtt(ulong clientId)
        {
            var l = Find(clientId);
            if (l == null || !SteamRoom.Ready) return 0;
            var status = new SteamNetConnectionRealTimeStatus_t();
            var lane = new SteamNetConnectionRealTimeLaneStatus_t();
            return SteamNetworkingSockets.GetConnectionRealTimeStatus(l.Handle, ref status, 0, ref lane) == EResult.k_EResultOK
                ? (ulong)Mathf.Max(0, status.m_nPing) : 0;
        }

        public override void DisconnectRemoteClient(ulong clientId) => Drop(Find(clientId));
        public override void DisconnectLocalClient() => Drop(Find(ServerClientId));

        public override void Shutdown()
        {
            while (links.Count > 0) Drop(links[0]);
            if (server && SteamRoom.Ready) SteamNetworkingSockets.CloseListenSocket(socket);
            server = false;
            statusChanged?.Dispose();
            statusChanged = null;
        }

        Link Find(ulong id)
        {
            foreach (var l in links) if (l.Id == id) return l;
            return null;
        }

        void Drop(Link l)
        {
            if (l == null) return;
            Close(l);
            links.Remove(l);
        }

        /// Linger: messages already sent, such as the reason for a refusal, still arrive.
        static void Close(Link l)
        {
            if (SteamRoom.Ready) SteamNetworkingSockets.CloseConnection(l.Handle, 0, null, true);
        }
    }
}
