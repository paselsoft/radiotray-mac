using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;

namespace RadioTray
{
    /// <summary>Le impostazioni, in %APPDATA%\RadioTray\settings.json.</summary>
    internal sealed class Settings
    {
        public string LastGroup;
        public string LastStation;
        public string LastOpenedUrl;
        public int Volume = 80;
        public bool Notifications = true;
        public bool PlayOnStart;
        /// <summary>Stazioni che scrivono "Titolo - Artista" invece di "Artista - Titolo".</summary>
        public List<string> SwappedStations = new List<string>();
        /// <summary>Stazioni di cui non si mostrano i titoli (sbagliati o vecchi).</summary>
        public List<string> IgnoredTitleStations = new List<string>();
        public bool HotKeys = true;
        public bool NowPlayingVisible;
        public bool NowPlayingOnTop;
        public bool NowPlayingAtLaunch;   // Linux: la finestra si apre sempre all'avvio, anche se era chiusa
        public bool NowPlayingHideTitle = true;   // barra del titolo solo al passaggio del mouse
        public Rectangle? NowPlayingBounds;
        public Rectangle? NowPlayingRadioBounds;          // la radio d'epoca ha dimensione e posizione sue
        public string Skin = "auto";
        public bool CheckUpdates = true;          // avviso di nuova versione, al massimo una volta al giorno
        public bool InstallUpdates = true;
        public int SearchMinBitrate;
        public List<string> FollowedShows = new List<string>();   // programmi seguiti (Shows.FollowKey)
        public int ShowAlertMinutes = 5;          // avviso dei programmi seguiti: minuti prima dell'inizio (0 = all'inizio)              // Cerca stazioni: qualità minima (kbps), 0 = tutte        // la nuova versione si installa dall'app (con un clic), invece di aprire la pagina
        public string LastUpdateCheck;            // data ISO 8601 (UTC)
        public bool StationVolumesEnabled = true; // ricorda il volume di ogni stazione
        public Dictionary<string, int> StationVolumes = new Dictionary<string, int>();   // chiave come le altre impostazioni per stazione
        public string OutputDevice;               // nome dell'uscita audio; null = predefinita di Windows
        public bool PauseOnLock = true;           // spegni quando si blocca il PC (Win+L)
        public bool ResumeAfterUnlock = true;     // e riaccendi allo sblocco
        public List<Show> Shows = new List<Show>();   // palinsesto personale (formato del Mac)          // "auto" = skin del mese, "classic", "1"…"12" = mese fisso   // dimensione e posizione della finestra In riproduzione
        public bool AlarmEnabled;
        public int AlarmMinutes = 7 * 60 + 30;
        public int AlarmDays = Alarm.Weekdays;
        public string AlarmGroup, AlarmStation;
        public bool AlarmFadeIn = true;
        public string AlarmLastFired;   // yyyy-MM-dd
        // sincronizzazione delle stazioni con GitHub
        public string SyncToken;        // chiave di GitHub cifrata per l'utente di Windows (DPAPI), base64
        public string SyncGistId, SyncGistUrl;
        public string SyncLast;         // ultima sincronizzazione riuscita, ISO 8601 (UTC)
        public string SyncError;        // ultimo errore, null se l'ultima è riuscita
        public string FmPlace;          // frequenze FM per: "RM-città", "RM", "SI-città", "SI"; null = non mostrarle

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(AppPaths.Settings)) return s;
                if (!(Json.Parse(File.ReadAllText(AppPaths.Settings, Encoding.UTF8)) is Dictionary<string, object> d)) return s;
                string Str(string k) => d.TryGetValue(k, out var v) ? v as string : null;
                bool Bool(string k, bool f) => d.TryGetValue(k, out var v) && v is bool b ? b : f;
                s.LastGroup = Str("lastGroup");
                s.LastStation = Str("lastStation");
                s.LastOpenedUrl = Str("lastOpenedUrl");
                if (d.TryGetValue("volume", out var vol) && vol is double dv) s.Volume = Math.Max(0, Math.Min(100, (int)dv));
                s.Notifications = Bool("notifications", true);
                s.PlayOnStart = Bool("playOnStart", false);
                List<string> Strings(string k) => d.TryGetValue(k, out var v) && v is List<object> l
                    ? l.OfType<string>().ToList() : new List<string>();
                s.SwappedStations = Strings("swappedStations");
                s.IgnoredTitleStations = Strings("ignoredTitleStations");
                int Int(string k, int f) => d.TryGetValue(k, out var v) && v is double n ? (int)n : f;
                s.HotKeys = Bool("hotKeys", true);
                s.NowPlayingVisible = Bool("nowPlayingVisible", false);
                s.NowPlayingOnTop = Bool("nowPlayingOnTop", false);
                s.NowPlayingAtLaunch = Bool("nowPlayingAtLaunch", false);
                s.NowPlayingHideTitle = Bool("nowPlayingHideTitle", true);
                s.Skin = Str("skin") ?? "auto";
                s.CheckUpdates = Bool("checkUpdates", true);
                s.LastUpdateCheck = Str("lastUpdateCheck");
                s.InstallUpdates = Bool("installUpdates", true);
                s.SearchMinBitrate = Int("searchMinBitrate", 0);
                s.FollowedShows = Strings("followedShows");
                s.ShowAlertMinutes = Math.Max(0, Math.Min(60, Int("showAlertMinutes", 5)));
                s.StationVolumesEnabled = Bool("stationVolumesEnabled", true);
                if (d.TryGetValue("stationVolumes", out var sv) && sv is Dictionary<string, object> svd)
                    foreach (var kv in svd) if (kv.Value is double sd) s.StationVolumes[kv.Key] = Math.Max(0, Math.Min(100, (int)sd));
                s.OutputDevice = Str("outputDevice");
                s.PauseOnLock = Bool("pauseOnLock", true);
                s.ResumeAfterUnlock = Bool("resumeAfterUnlock", true);
                s.Shows = RadioTray.Shows.ShowsFromJson(d.TryGetValue("shows", out var shows) ? shows : null);
                if (d.TryGetValue("nowPlayingRadioBounds", out var rb) && rb is List<object> rl && rl.Count == 4 && rl.All(o => o is double))
                {
                    var n = rl.Select(o => (int)(double)o).ToArray();
                    if (n[2] > 0 && n[3] > 0) s.NowPlayingRadioBounds = new Rectangle(n[0], n[1], n[2], n[3]);
                }
                if (d.TryGetValue("nowPlayingBounds", out var nb) && nb is List<object> nl && nl.Count == 4 && nl.All(o => o is double))
                {
                    var n = nl.Cast<double>().Select(v => (int)v).ToArray();
                    if (n[2] > 0 && n[3] > 0) s.NowPlayingBounds = new Rectangle(n[0], n[1], n[2], n[3]);
                }
                s.AlarmEnabled = Bool("alarmEnabled", false);
                s.AlarmMinutes = Math.Max(0, Math.Min(24 * 60 - 1, Int("alarmMinutes", s.AlarmMinutes)));
                s.AlarmDays = Int("alarmDays", s.AlarmDays) & Alarm.EveryDay;
                s.AlarmGroup = Str("alarmGroup");
                s.AlarmStation = Str("alarmStation");
                s.AlarmFadeIn = Bool("alarmFadeIn", true);
                s.AlarmLastFired = Str("alarmLastFired");
                s.SyncToken = Str("syncToken");
                s.SyncGistId = Str("syncGistId");
                s.SyncGistUrl = Str("syncGistUrl");
                s.SyncLast = Str("syncLast");
                s.SyncError = Str("syncError");
                s.FmPlace = Str("fmPlace");
            }
            catch (Exception e)
            {
                Log.Write("Impostazioni non leggibili, si usano quelle predefinite: " + e.Message);
            }
            return s;
        }

        public void Save()
        {
            var d = new Dictionary<string, object>
            {
                ["lastGroup"] = LastGroup,
                ["lastStation"] = LastStation,
                ["lastOpenedUrl"] = LastOpenedUrl,
                ["volume"] = Volume,
                ["notifications"] = Notifications,
                ["playOnStart"] = PlayOnStart,
                ["swappedStations"] = SwappedStations,
                ["ignoredTitleStations"] = IgnoredTitleStations,
                ["hotKeys"] = HotKeys,
                ["nowPlayingVisible"] = NowPlayingVisible,
                ["nowPlayingOnTop"] = NowPlayingOnTop,
                ["nowPlayingAtLaunch"] = NowPlayingAtLaunch,
                ["nowPlayingHideTitle"] = NowPlayingHideTitle,
                ["skin"] = Skin,
                ["checkUpdates"] = CheckUpdates,
                ["lastUpdateCheck"] = LastUpdateCheck,
                ["installUpdates"] = InstallUpdates,
                ["searchMinBitrate"] = SearchMinBitrate,
                ["followedShows"] = FollowedShows.Cast<object>().ToList(),
                ["showAlertMinutes"] = ShowAlertMinutes,
                ["stationVolumesEnabled"] = StationVolumesEnabled,
                ["stationVolumes"] = StationVolumes.ToDictionary(kv => kv.Key, kv => (object)kv.Value),
                ["outputDevice"] = OutputDevice,
                ["pauseOnLock"] = PauseOnLock,
                ["resumeAfterUnlock"] = ResumeAfterUnlock,
                ["shows"] = Shows.Select(RadioTray.Shows.ShowToJson).Cast<object>().ToList(),
                ["nowPlayingRadioBounds"] = NowPlayingRadioBounds.HasValue
                    ? new List<object> { NowPlayingRadioBounds.Value.X, NowPlayingRadioBounds.Value.Y, NowPlayingRadioBounds.Value.Width, NowPlayingRadioBounds.Value.Height } : null,
                ["nowPlayingBounds"] = NowPlayingBounds.HasValue
                    ? new List<object> { NowPlayingBounds.Value.X, NowPlayingBounds.Value.Y, NowPlayingBounds.Value.Width, NowPlayingBounds.Value.Height }
                    : null,
                ["alarmEnabled"] = AlarmEnabled,
                ["alarmMinutes"] = AlarmMinutes,
                ["alarmDays"] = AlarmDays,
                ["alarmGroup"] = AlarmGroup,
                ["alarmStation"] = AlarmStation,
                ["alarmFadeIn"] = AlarmFadeIn,
                ["alarmLastFired"] = AlarmLastFired,
                ["syncToken"] = SyncToken,
                ["syncGistId"] = SyncGistId,
                ["syncGistUrl"] = SyncGistUrl,
                ["syncLast"] = SyncLast,
                ["syncError"] = SyncError,
                ["fmPlace"] = FmPlace,
            };
            try
            {
                AppPaths.Ensure();
                string tmp = AppPaths.Settings + ".tmp";
                File.WriteAllText(tmp, Json.Write(d), new UTF8Encoding(false));
                if (File.Exists(AppPaths.Settings)) File.Replace(tmp, AppPaths.Settings, null);
                else File.Move(tmp, AppPaths.Settings);
            }
            catch (Exception e)
            {
                Log.Write("Impossibile salvare le impostazioni: " + e.Message);
            }
        }
    }
}
