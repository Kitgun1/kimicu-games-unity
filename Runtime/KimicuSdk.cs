using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using UnityEngine;

namespace Kimicu.Games
{
    /// <summary>Call on Unity's main thread. The WebGL adapter is supplied by the target platform.</summary>
    public static class KimicuSdk
    {
        [Serializable] public sealed class Player { public string name; public bool guest; }
        [Serializable] public sealed class Ads { public bool interstitial, rewarded; }
        [Serializable] public sealed class AdResult { public string status; public bool rewarded; }

        [Serializable]
        public sealed class Session
        {
            public string game, platform, language, inviteCode;
            public Player player;
            public Ads ads;
            public int best;
            public bool preview, rooms, sound, paused;
        }

        [Serializable] public sealed class Participant { public string id; public bool connected; }

        [Serializable]
        public sealed class RoomState
        {
            public string code, game, version, mode, playerId, hostId, snapshotJson;
            public bool isHost;
            public int maxPlayers;
            public Participant[] players;
        }

        [Serializable]
        public sealed class RoomEvent
        {
            public string name, from, type, dataJson, hostId, snapshotJson, status, reason;
            public bool isHost;
            public RoomState state;
        }

        [Serializable] private sealed class Visibility { public bool paused = false, sound = false; }

        [Serializable]
        private sealed class Args
        {
            public string name, dataJson, placement, mode, version, code, to;
            public bool hasValue, hasLevel;
            public int score, level, maxPlayers;
            public float percent;
            public double value;
        }

        public static Session Current { get; private set; }
        public static event Action<bool> SoundChanged;
        // Arguments: paused, sound. Pause gameplay and audio when paused is true.
        public static event Action<bool, bool> VisibilityChanged;

        private static Task<Session> initialization;
        private static readonly Dictionary<int, TaskCompletionSource<string>> Pending =
            new Dictionary<int, TaskCompletionSource<string>>();

    #if UNITY_WEBGL && !UNITY_EDITOR
        private delegate void Response(int id, int kind, string data);
        private static readonly Response Callback = Receive;
        private static int serial;

        [DllImport("__Internal")] private static extern int Kimicu_Available();
        [DllImport("__Internal")] private static extern void Kimicu_Request(int id, string action, string args, Response callback);
        [DllImport("__Internal")] private static extern void Kimicu_Shutdown();

        [AOT.MonoPInvokeCallback(typeof(Response))]
    #endif
        private static void Receive(int id, int kind, string data)
        {
            try
            {
                if (id != 0)
                {
                    TaskCompletionSource<string> request;
                    if (!Pending.TryGetValue(id, out request)) return;
                    Pending.Remove(id);
                    if (kind == 5) request.TrySetResult(String.Empty);
                    else if (kind == 1) request.TrySetResult(String.IsNullOrEmpty(data) ? null : data);
                    else request.TrySetException(new InvalidOperationException(data));
                    return;
                }
                if (Current == null) return;
                if (kind == 2)
                {
                    var value = JsonUtility.FromJson<Visibility>(data);
                    Current.paused = value.paused;
                    Current.sound = value.sound;
                    VisibilityChanged?.Invoke(value.paused, value.sound);
                }
                else if (kind == 3)
                {
                    Current.sound = data == "true";
                    SoundChanged?.Invoke(Current.sound);
                }
                else if (kind == 4) Rooms.Receive(JsonUtility.FromJson<RoomEvent>(data));
            }
            catch (Exception error)
            {
                // Never unwind an exception through an unmanaged WebAssembly callback.
                Debug.LogException(error);
            }
        }
        public static bool IsAvailable
        {
            get
            {
    #if UNITY_WEBGL && !UNITY_EDITOR
                return Kimicu_Available() != 0;
    #else
                return false;
    #endif
            }
        }

        private static Task<string> Call(string action, Args args = null)
        {
    #if UNITY_WEBGL && !UNITY_EDITOR
            if (!IsAvailable)
                return Task.FromException<string>(new InvalidOperationException("Load the Kimicu browser adapter before Unity."));
            if (action != "init" && Current == null)
                return Task.FromException<string>(new InvalidOperationException("Await KimicuSdk.InitAsync() first."));
            do { serial = serial == Int32.MaxValue ? 1 : serial + 1; } while (Pending.ContainsKey(serial));
            int id = serial;
            var source = new TaskCompletionSource<string>();
            Pending.Add(id, source);
            try
            {
                Kimicu_Request(id, action, args == null ? "{}" : JsonUtility.ToJson(args), Callback);
            }
            catch (Exception error)
            {
                Pending.Remove(id);
                source.TrySetException(error);
            }
            return source.Task;
    #else
            return Task.FromException<string>(new PlatformNotSupportedException("Kimicu requires a Unity WebGL player in a browser."));
    #endif
        }

        public static Task<Session> InitAsync()
        {
            if (initialization == null || initialization.IsFaulted || initialization.IsCanceled)
            {
                Application.quitting -= Shutdown;
                Application.quitting += Shutdown;
                initialization = Initialize();
            }
            return initialization;
        }

        private static async Task<Session> Initialize()
        {
            string json = await Call("init");
            Current = JsonUtility.FromJson<Session>(json) ?? throw new InvalidOperationException("Missing Kimicu session.");
            return Current;
        }

        public static Task ProgressAsync(float percent) => Call("progress", new Args { percent = percent });
        public static Task ReadyAsync() => Call("ready");
        public static Task StartAsync() => Call("start");
        public static async Task<bool> FinishAsync(int score = 0) =>
            await Call("finish", new Args { score = score }) == "true";

        // Raw JSON. A missing checkpoint is null. SaveAsync(null) explicitly clears the checkpoint.
        public static Task<string> LoadAsync() => Call("storage.get");
        public static Task SaveAsync(string json) => Call("storage.set", new Args { dataJson = json ?? "null" });

        // Read a save written by the previous Bridge integration of this game, without modifying it.
        public static Task<string> ReadPlaygamaAsync(string key)
        {
            if (String.IsNullOrWhiteSpace(key) || key.StartsWith("kimicu_", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Expected a non-reserved legacy save key.", nameof(key));
            return Call("storage.readPlaygama", new Args { name = key });
        }

        public static async Task<bool> EventAsync(string name, double? value = null, int? level = null) =>
            await Call("analytics.event", new Args {
                name = name, value = value.GetValueOrDefault(), hasValue = value.HasValue,
                level = level.GetValueOrDefault(), hasLevel = level.HasValue
            }) == "true";

        public static async Task<bool> LevelAsync(string step, int level, double? value = null) =>
            await Call("analytics.progress", new Args {
                name = step, level = level, value = value.GetValueOrDefault(), hasValue = value.HasValue
            }) == "true";

        public static async Task<long?> BalanceAsync()
        {
            string balance = await Call("coins.balance");
            return balance == null ? (long?)null : Int64.Parse(balance, CultureInfo.InvariantCulture);
        }

        public static async Task<AdResult> InterstitialAsync(string placement = null) =>
            JsonUtility.FromJson<AdResult>(await Call("ads.interstitial", new Args { placement = placement }));

        // Grant a reward only if the result's rewarded field is true.
        public static async Task<AdResult> RewardedAsync(string placement = null) =>
            JsonUtility.FromJson<AdResult>(await Call("ads.rewarded", new Args { placement = placement }));

        public static class Rooms
        {
            public static string InviteCode => String.IsNullOrEmpty(Current?.inviteCode) ? null : Current.inviteCode;
            public static event Action<RoomEvent> Changed;

            internal static void Receive(RoomEvent value) => Changed?.Invoke(value);
            internal static void Reset() => Changed = null;

            private static async Task<RoomState> Read(string method, Args args = null)
            {
                string result = await Call(method, args);
                if (result == null) return null;
                if (Current != null) Current.inviteCode = null;
                return JsonUtility.FromJson<RoomState>(result);
            }

            public static Task<RoomState> CreateAsync(int maxPlayers = 4, string mode = "default", string version = "1") =>
                Read("rooms.create", new Args { maxPlayers = maxPlayers, mode = mode, version = version });

            public static Task<RoomState> QuickAsync(int maxPlayers = 4, string mode = "default", string version = "1") =>
                Read("rooms.quick", new Args { maxPlayers = maxPlayers, mode = mode, version = version });

            public static Task<RoomState> JoinAsync(string code, string version = "1") =>
                Read("rooms.join", new Args { code = code, version = version });

            public static Task<RoomState> StateAsync() => Read("rooms.state");
            public static Task SendAsync(string type, string dataJson, string to = "others") =>
                Call("rooms.send", new Args { name = type, dataJson = dataJson ?? "null", to = to });

            public static Task SnapshotAsync(string dataJson) =>
                Call("rooms.snapshot", new Args { dataJson = dataJson ?? "null" });

            public static Task LeaveAsync() => Call("rooms.leave");
            public static Task<string> InviteLinkAsync() => Call("rooms.inviteLink");
            public static async Task<bool> InviteAsync() => await Call("rooms.invite") == "true";
        }

        // Only on final teardown, not on scene changes. InitAsync can be called again afterwards.
        public static void Shutdown()
        {
            Application.quitting -= Shutdown;
            initialization = null;
            Current = null;
            SoundChanged = null;
            VisibilityChanged = null;
            Rooms.Reset();
    #if UNITY_WEBGL && !UNITY_EDITOR
            Kimicu_Shutdown();
    #endif
            var waiting = new List<TaskCompletionSource<string>>(Pending.Values);
            Pending.Clear();
            foreach (var request in waiting) request.TrySetCanceled();
        }
    }
}
