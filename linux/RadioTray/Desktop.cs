using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Tmds.DBus;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("linux")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("RadioTray.Linux.Prove")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(Tmds.DBus.Connection.DynamicAssemblyName)]

namespace RadioTray
{
    [DBusInterface("org.freedesktop.Notifications")]
    internal interface INotifications : IDBusObject
    {
        Task<uint> NotifyAsync(string app, uint replaces, string icon, string summary, string body, string[] actions, IDictionary<string, object> hints, int timeout);
        Task<string[]> GetCapabilitiesAsync();
        Task<IDisposable> WatchActionInvokedAsync(Action<(uint id, string action)> handler, Action<Exception> onError = null);
    }

    [DBusInterface("org.kde.StatusNotifierWatcher")]
    internal interface IStatusNotifierWatcher : IDBusObject
    {
        Task RegisterStatusNotifierItemAsync(string service);
        Task<T> GetAsync<T>(string prop);
    }

    [DBusInterface("org.mpris.MediaPlayer2")]
    internal interface IMprisRoot : IDBusObject
    {
        Task RaiseAsync();
        Task QuitAsync();
        Task<object> GetAsync(string prop);
        Task<IDictionary<string, object>> GetAllAsync();
        Task SetAsync(string prop, object val);
        Task<IDisposable> WatchPropertiesAsync(Action<PropertyChanges> handler);
    }

    [DBusInterface("org.mpris.MediaPlayer2.Player")]
    internal interface IMprisPlayer : IDBusObject
    {
        Task NextAsync();
        Task PreviousAsync();
        Task PauseAsync();
        Task PlayPauseAsync();
        Task StopAsync();
        Task PlayAsync();
        Task SeekAsync(long offset);
        Task SetPositionAsync(ObjectPath track, long position);
        Task OpenUriAsync(string uri);
        Task<object> GetAsync(string prop);
        Task<IDictionary<string, object>> GetAllAsync();
        Task SetAsync(string prop, object val);
        Task<IDisposable> WatchPropertiesAsync(Action<PropertyChanges> handler);
    }

    /// <summary>Quello che il pannello del desktop sa di noi: stato, brano, volume.</summary>
    internal sealed class NowPlaying
    {
        public string Status = "Stopped", Title = "", Artist = "", Station = "", Url = "", Cover;
        public int Volume = 80;
        public bool CanPlay;
    }

    /// <summary>
    /// Il desktop, attraverso D-Bus: notifiche e controllo del lettore (MPRIS: tasti multimediali e riquadro audio del pannello).
    /// Se manca il bus l'app funziona lo stesso, senza queste due cose.
    /// </summary>
    internal sealed class Desktop : IMprisRoot, IMprisPlayer, IDisposable
    {
        private const string Identity = "RadioTray";
        private readonly SynchronizationContext _ui;
        private readonly Action<string> _command;
        private readonly Action<int> _setVolume;
        private Connection _bus;
        private INotifications _notifications;
        private bool _canAct;
        private uint _songNotification;
        private readonly Queue<(uint id, Action action)> _actions = new Queue<(uint, Action)>();   // quelle ancora valide: le ultime dieci
        private NowPlaying _now = new NowPlaying();
        private int _track;
        private Action<PropertyChanges> RootChanged, PlayerChanged;

        public ObjectPath ObjectPath => new ObjectPath("/org/mpris/MediaPlayer2");

        /// <summary>command riceve "play-pause", "play", "stop", "next", "previous", "quit".</summary>
        public Desktop(SynchronizationContext ui, Action<string> command, Action<int> setVolume)
        {
            _ui = ui;
            _command = command;
            _setVolume = setVolume;
        }

        public async Task ConnectAsync()
        {
            try
            {
                _bus = new Connection(Address.Session);
                await _bus.ConnectAsync().ConfigureAwait(false);
            }
            catch (Exception e)
            {
                Log.Write("D-Bus non disponibile, niente notifiche e tasti dal pannello: " + e.Message);
                _bus = null;
                return;
            }
            try
            {
                await _bus.RegisterObjectAsync(this).ConfigureAwait(false);
                await _bus.RegisterServiceAsync("org.mpris.MediaPlayer2.radiotray").ConfigureAwait(false);
            }
            catch (Exception e) { Log.Write("MPRIS non disponibile: " + e); }
            try
            {
                var n = _bus.CreateProxy<INotifications>("org.freedesktop.Notifications", "/org/freedesktop/Notifications");
                _canAct = Array.IndexOf(await n.GetCapabilitiesAsync().ConfigureAwait(false), "actions") >= 0;
                await n.WatchActionInvokedAsync(x => _ui.Post(_ => { foreach (var a in _actions) if (a.id == x.id) { a.action(); break; } }, null)).ConfigureAwait(false);
                _notifications = n;
            }
            catch (Exception e) { Log.Write("Notifiche non disponibili: " + e.Message); }
            try { await _bus.ResolveServiceOwnerAsync(TrayWatcher, e => { if (!string.IsNullOrEmpty(e.NewOwner)) _ = ShowIconAgain(); }).ConfigureAwait(false); }
            catch (Exception e) { Log.Write("Riavvii del pannello non seguiti: " + e.Message); }
        }

        private const string TrayWatcher = "org.kde.StatusNotifierWatcher";

        /// <summary>Quando il pannello riparte dimentica le icone, e Avalonia non annuncia di nuovo la nostra: lo si fa qui.</summary>
        private async Task ShowIconAgain()
        {
            try
            {
                await Task.Delay(1500).ConfigureAwait(false);   // il pannello finisce di aprirsi
                string mine = $"org.kde.StatusNotifierItem-{Environment.ProcessId}-";
                string item = Array.Find(await _bus.ListServicesAsync().ConfigureAwait(false), s => s.StartsWith(mine, StringComparison.Ordinal));
                if (item == null) return;
                var watcher = _bus.CreateProxy<IStatusNotifierWatcher>(TrayWatcher, "/StatusNotifierWatcher");
                var shown = await watcher.GetAsync<string[]>("RegisteredStatusNotifierItems").ConfigureAwait(false);
                if (Array.Exists(shown, s => s.StartsWith(item, StringComparison.Ordinal))) return;
                await watcher.RegisterStatusNotifierItemAsync(item).ConfigureAwait(false);
                Log.Write("Il pannello è ripartito: icona rimessa");
            }
            catch (Exception e) { Log.Write("Icona non rimessa nel pannello: " + e.Message); }
        }

        /// <summary>Una notifica; song = prende il posto di quella del brano precedente. action: il pulsante, se il desktop li mostra.</summary>
        public async void Notify(string title, string text, bool song = false, string actionLabel = null, Action action = null)
        {
            var n = _notifications;
            if (n == null) return;
            try
            {
                string body = (text ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
                var actions = _canAct && action != null ? new[] { "azione", actionLabel } : Array.Empty<string>();
                var hints = new Dictionary<string, object> { ["desktop-entry"] = "radiotray", ["transient"] = song };
                uint id = await n.NotifyAsync(Identity, song ? _songNotification : 0, "radiotray", title ?? "", body, actions, hints, 6000);
                if (song) _songNotification = id;
                if (action != null) _actions.Enqueue((id, action));
                while (_actions.Count > 10) _actions.Dequeue();
            }
            catch (Exception e) { Log.Write("Notifica non mostrata: " + e.Message); }
        }

        #region MPRIS

        private void Send(string command) => _ui.Post(_ => _command(command), null);

        /// <summary>Lo stato è cambiato: lo si dice al pannello.</summary>
        public void Update(NowPlaying now)
        {
            var old = _now;
            if (old.Title != now.Title || old.Artist != now.Artist || old.Station != now.Station) _track++;
            _now = now;
            var changed = new List<KeyValuePair<string, object>>();
            var before = Player(old);
            foreach (var kv in Player(now))
                if (kv.Key == "Metadata" ? old.Title != now.Title || old.Artist != now.Artist || old.Station != now.Station || old.Cover != now.Cover : !Equals(before[kv.Key], kv.Value))
                    changed.Add(kv);
            if (changed.Count > 0) PlayerChanged?.Invoke(new PropertyChanges(changed.ToArray()));
        }

        private IDictionary<string, object> Metadata(NowPlaying n)
        {
            var m = new Dictionary<string, object> { ["mpris:trackid"] = new ObjectPath("/it/paselsoft/radiotray/brano" + _track) };
            string title = n.Title.Length > 0 ? n.Title : n.Station;
            if (title.Length > 0) m["xesam:title"] = title;
            if (n.Artist.Length > 0) m["xesam:artist"] = new[] { n.Artist };
            if (n.Station.Length > 0) m["xesam:album"] = n.Station;
            if (n.Url.Length > 0) m["xesam:url"] = n.Url;
            if (!string.IsNullOrEmpty(n.Cover)) m["mpris:artUrl"] = n.Cover;
            return m;
        }

        private Dictionary<string, object> Player(NowPlaying n) => new Dictionary<string, object>
        {
            ["PlaybackStatus"] = n.Status, ["LoopStatus"] = "None", ["Rate"] = 1.0, ["Shuffle"] = false, ["Metadata"] = Metadata(n), ["Volume"] = n.Volume / 100.0,
            ["Position"] = 0L, ["MinimumRate"] = 1.0, ["MaximumRate"] = 1.0, ["CanGoNext"] = n.CanPlay, ["CanGoPrevious"] = n.CanPlay, ["CanPlay"] = n.CanPlay,
            ["CanPause"] = n.CanPlay, ["CanSeek"] = false, ["CanControl"] = true,
        };

        private static readonly Dictionary<string, object> Root = new Dictionary<string, object>
        {
            ["CanQuit"] = true, ["CanRaise"] = false, ["HasTrackList"] = false, ["Identity"] = Identity, ["DesktopEntry"] = "radiotray",
            ["SupportedUriSchemes"] = Array.Empty<string>(), ["SupportedMimeTypes"] = Array.Empty<string>(),
        };

        private static Task<object> Value(Dictionary<string, object> all, string prop) =>
            all.TryGetValue(prop, out var v) ? Task.FromResult(v) : throw new DBusException("org.freedesktop.DBus.Error.UnknownProperty", prop);

        private sealed class Subscription : IDisposable
        {
            private Action _end;
            public Subscription(Action end) { _end = end; }
            public void Dispose() { _end?.Invoke(); _end = null; }
        }

        private static Task<IDisposable> Watch(Action<Action<PropertyChanges>> remove, Action<PropertyChanges> handler, Action<PropertyChanges> _) =>
            Task.FromResult<IDisposable>(new Subscription(() => remove(handler)));

        Task IMprisRoot.RaiseAsync() => Task.CompletedTask;
        Task IMprisRoot.QuitAsync() { Send("quit"); return Task.CompletedTask; }
        Task<object> IMprisRoot.GetAsync(string prop) => Value(Root, prop);
        Task<IDictionary<string, object>> IMprisRoot.GetAllAsync() => Task.FromResult<IDictionary<string, object>>(Root);
        Task IMprisRoot.SetAsync(string prop, object val) => Task.CompletedTask;
        Task<IDisposable> IMprisRoot.WatchPropertiesAsync(Action<PropertyChanges> handler) => Watch(h => RootChanged -= h, handler, RootChanged += handler);

        Task IMprisPlayer.NextAsync() { Send("next"); return Task.CompletedTask; }
        Task IMprisPlayer.PreviousAsync() { Send("previous"); return Task.CompletedTask; }
        Task IMprisPlayer.PauseAsync() { Send("stop"); return Task.CompletedTask; }   // una radio in diretta non si mette in pausa: si spegne
        Task IMprisPlayer.PlayPauseAsync() { Send("play-pause"); return Task.CompletedTask; }
        Task IMprisPlayer.StopAsync() { Send("stop"); return Task.CompletedTask; }
        Task IMprisPlayer.PlayAsync() { Send("play"); return Task.CompletedTask; }
        Task IMprisPlayer.SeekAsync(long offset) => Task.CompletedTask;
        Task IMprisPlayer.SetPositionAsync(ObjectPath track, long position) => Task.CompletedTask;
        Task IMprisPlayer.OpenUriAsync(string uri) => Task.CompletedTask;
        Task<object> IMprisPlayer.GetAsync(string prop) => Value(Player(_now), prop);
        Task<IDictionary<string, object>> IMprisPlayer.GetAllAsync() => Task.FromResult<IDictionary<string, object>>(Player(_now));
        Task IMprisPlayer.SetAsync(string prop, object val)
        {
            if (prop == "Volume" && val is double v) _ui.Post(_ => _setVolume((int)Math.Round(v * 100)), null);
            return Task.CompletedTask;
        }
        Task<IDisposable> IMprisPlayer.WatchPropertiesAsync(Action<PropertyChanges> handler) => Watch(h => PlayerChanged -= h, handler, PlayerChanged += handler);

        #endregion

        public void Dispose() { _bus?.Dispose(); }
    }
}
