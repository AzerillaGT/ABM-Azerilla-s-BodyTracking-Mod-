using System.Collections.Generic;
using System.Reflection;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

namespace ABM
{
    static class ElbowSync
    {
        const byte EventCode = 178;
        const string PlayerProperty = "ABM";
        const float SendInterval = 0.1f, KeepAlive = 0.5f, TargetRefresh = 2f, Timeout = 1.5f;

        class Owner
        {
            public int actor = -1;
            public float nextCheck;
        }

        class Packet
        {
            public Vector3 poleLeft, reachLeft, poleRight, reachRight;
            public float time;
        }

        class Remote
        {
            public readonly int actor;
            GorillaIK ik;
            Arm left, right;
            Transform headBone;
            Quaternion headOffset;
            bool taken;
            Vector3 poleLeft, reachLeft, poleRight, reachRight;

            public Remote(VRRig rig, int actor, Packet packet)
            {
                this.actor = actor;
                poleLeft = packet.poleLeft;
                reachLeft = packet.reachLeft;
                poleRight = packet.poleRight;
                reachRight = packet.reachRight;
                ik = rig.GetComponent<GorillaIK>();
                if (ik == null) return;
                left = Arm.Find(ik, rig.transform, "L", rig.leftHand.rigTarget, null);
                right = Arm.Find(ik, rig.transform, "R", rig.rightHand.rigTarget, null);
                headBone = ik.headBone;
                if (headBone != null) headOffset = Quaternion.Inverse(rig.head.rigTarget.rotation) * headBone.rotation;
            }

            public void Apply(VRRig rig, Packet packet)
            {
                if (left == null || right == null) return;
                if (!taken) { ik.enabled = false; taken = true; }
                float k = 1f - Mathf.Exp(-Time.deltaTime * 15f);
                poleLeft = Vector3.Lerp(poleLeft, packet.poleLeft, k);
                reachLeft = Vector3.Lerp(reachLeft, packet.reachLeft, k);
                poleRight = Vector3.Lerp(poleRight, packet.poleRight, k);
                reachRight = Vector3.Lerp(reachRight, packet.reachRight, k);
                if (headBone != null) headBone.rotation = rig.head.rigTarget.rotation * headOffset;
                Quaternion body = rig.transform.rotation;
                left.Follow(body, reachLeft, poleLeft, -1f);
                right.Follow(body, reachRight, poleRight, 1f);
            }

            public void Release()
            {
                if (!taken) return;
                left.Reset();
                right.Reset();
                ik.enabled = true;
            }
        }

        static readonly Dictionary<int, Packet> packets = new Dictionary<int, Packet>();
        static readonly Dictionary<VRRig, Remote> rigs = new Dictionary<VRRig, Remote>();
        static readonly Dictionary<VRRig, Owner> owners = new Dictionary<VRRig, Owner>();
        static readonly byte[] payload = new byte[12];
        static readonly byte[] lastSent = new byte[12];
        static readonly List<int> found = new List<int>();
        static readonly RaiseEventOptions options = new RaiseEventOptions();
        static int[] targets = new int[0];
        static bool listening;
        static float nextSend, nextAnnounce, nextRefresh, lastSendTime;

        public static void Announce()
        {
            if (!listening)
            {
                PhotonNetwork.NetworkingClient.EventReceived += Receive;
                listening = true;
            }
            if (!Settings.SyncElbows.Value || !PhotonNetwork.InRoom || Time.time < nextAnnounce) return;
            nextAnnounce = Time.time + 3f;
            if (PhotonNetwork.LocalPlayer.CustomProperties.ContainsKey(PlayerProperty)) return;
            ExitGames.Client.Photon.Hashtable properties = new ExitGames.Client.Photon.Hashtable();
            properties[PlayerProperty] = true;
            PhotonNetwork.LocalPlayer.SetCustomProperties(properties);
        }

        public static void Send(Arm left, Arm right)
        {
            float now = Time.time;
            if (!Settings.SyncElbows.Value || !PhotonNetwork.InRoom)
            {
                nextRefresh = 0f;
                return;
            }
            if (now < nextSend) return;
            nextSend = now + SendInterval;
            if (now >= nextRefresh) RefreshTargets(now);
            if (targets.Length == 0) return;

            Pack(payload, 0, left.SentPole);
            Pack(payload, 3, left.SentReach);
            Pack(payload, 6, right.SentPole);
            Pack(payload, 9, right.SentReach);
            if (now - lastSendTime < KeepAlive && !Changed()) return;

            lastSendTime = now;
            System.Array.Copy(payload, lastSent, payload.Length);
            options.TargetActors = targets;
            PhotonNetwork.RaiseEvent(EventCode, payload, options, SendOptions.SendUnreliable);
        }

        static void RefreshTargets(float now)
        {
            nextRefresh = now + TargetRefresh;
            found.Clear();
            foreach (var pair in PhotonNetwork.CurrentRoom.Players)
                if (!pair.Value.IsLocal && pair.Value.CustomProperties.ContainsKey(PlayerProperty)) found.Add(pair.Key);
            targets = found.ToArray();
        }

        static bool Changed()
        {
            for (int i = 0; i < payload.Length; i++)
                if (Mathf.Abs((sbyte)payload[i] - (sbyte)lastSent[i]) > 2) return true;
            return false;
        }

        static void Receive(EventData data)
        {
            if (data.Code != EventCode) return;
            byte[] bytes = data.CustomData as byte[];
            if (bytes == null || bytes.Length != 12) return;
            Packet packet;
            if (!packets.TryGetValue(data.Sender, out packet)) packets[data.Sender] = packet = new Packet();
            packet.poleLeft = Unpack(bytes, 0);
            packet.reachLeft = Unpack(bytes, 3);
            packet.poleRight = Unpack(bytes, 6);
            packet.reachRight = Unpack(bytes, 9);
            packet.time = Time.time;
        }

        public static void Apply(VRRig rig)
        {
            if (packets.Count == 0) return;
            Remote remote;
            rigs.TryGetValue(rig, out remote);
            int actor = Actor(rig);
            Packet packet = null;
            bool fresh = actor > 0 && packets.TryGetValue(actor, out packet) && Time.time - packet.time < Timeout;
            if (remote != null && (!fresh || remote.actor != actor))
            {
                remote.Release();
                rigs.Remove(rig);
                remote = null;
            }
            if (!fresh) return;
            if (remote == null) rigs[rig] = remote = new Remote(rig, actor, packet);
            remote.Apply(rig, packet);
        }

        static int Actor(VRRig rig)
        {
            Owner owner;
            if (!owners.TryGetValue(rig, out owner)) owners[rig] = owner = new Owner();
            if (Time.time >= owner.nextCheck)
            {
                owner.nextCheck = Time.time + 0.5f;
                owner.actor = FindActor(rig);
            }
            return owner.actor;
        }

        static int FindActor(VRRig rig)
        {
            object player = Member(rig, "OwningNetPlayer") ?? Member(rig, "Creator");
            object number = player == null ? null : Member(player, "ActorNumber");
            return number is int ? (int)number : -1;
        }

        static object Member(object target, string name)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            System.Type type = target.GetType();
            PropertyInfo property = type.GetProperty(name, flags);
            if (property != null) return property.GetValue(target, null);
            FieldInfo field = type.GetField(name, flags);
            return field == null ? null : field.GetValue(target);
        }

        static void Pack(byte[] data, int at, Vector3 value)
        {
            data[at] = Pack(value.x);
            data[at + 1] = Pack(value.y);
            data[at + 2] = Pack(value.z);
        }

        static byte Pack(float value)
        {
            return unchecked((byte)(sbyte)Mathf.RoundToInt(Mathf.Clamp(value, -1f, 1f) * 127f));
        }

        static Vector3 Unpack(byte[] data, int at)
        {
            return new Vector3((sbyte)data[at], (sbyte)data[at + 1], (sbyte)data[at + 2]) / 127f;
        }
    }
}
