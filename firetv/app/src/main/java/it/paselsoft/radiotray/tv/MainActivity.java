package it.paselsoft.radiotray.tv;

import android.annotation.SuppressLint;
import android.app.Activity;
import android.content.ActivityNotFoundException;
import android.content.ComponentName;
import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.view.KeyEvent;
import android.webkit.JavascriptInterface;
import android.webkit.WebChromeClient;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import androidx.media3.common.C;
import androidx.media3.common.MediaItem;
import androidx.media3.common.MediaMetadata;
import androidx.media3.common.PlaybackException;
import androidx.media3.common.Player;
import androidx.media3.session.MediaController;
import androidx.media3.session.SessionToken;
import com.google.common.util.concurrent.ListenableFuture;
import java.io.IOException;
import java.io.InputStream;
import java.io.SequenceInputStream;
import java.util.Map;
import org.json.JSONException;
import org.json.JSONObject;

/** Il sito RadioTray a tutto schermo; l'audio passa dal lettore di PlayerService (vedi assets/lettore.js). */
public class MainActivity extends Activity {
    private static final String HOST = "paselsoft.github.io", BASE = "/radiotray-mac/", HOME = "https://" + HOST + BASE;
    private static final String RAIPLAY = "it.rainet.androidtv";
    private static final Map<String, String> TYPES = Map.of("html", "text/html", "js", "text/javascript", "css", "text/css",
            "png", "image/png", "webmanifest", "application/manifest+json");

    private final Handler main = new Handler(Looper.getMainLooper());
    private WebView web;
    private ListenableFuture<MediaController> connecting;
    private MediaController player;
    private volatile String state = "{}";   // letto da JavaScript in un altro thread
    private String error = "";

    @SuppressLint("SetJavaScriptEnabled")
    @Override protected void onCreate(Bundle saved) {
        super.onCreate(saved);
        web = new WebView(this);
        web.getSettings().setJavaScriptEnabled(true);
        web.getSettings().setDomStorageEnabled(true);
        web.getSettings().setAllowFileAccess(false);
        web.getSettings().setAllowContentAccess(false);
        web.setWebChromeClient(new WebChromeClient());
        web.setWebViewClient(new Pages());
        web.addJavascriptInterface(new Bridge(), "RadioTrayApp");
        WebView.setWebContentsDebuggingEnabled((getApplicationInfo().flags & android.content.pm.ApplicationInfo.FLAG_DEBUGGABLE) != 0);
        setContentView(web);
        web.requestFocus();

        connecting = new MediaController.Builder(this, new SessionToken(this, new ComponentName(this, PlayerService.class))).buildAsync();
        connecting.addListener(() -> {
            try { player = connecting.get(); } catch (Exception e) { error = "lettore non disponibile"; }
            if (player != null) player.addListener(new Player.Listener() {
                @Override public void onEvents(Player p, Player.Events events) {
                    if (events.contains(Player.EVENT_PLAYER_ERROR)) {
                        PlaybackException e = p.getPlayerError();
                        error = e == null ? "" : e.getErrorCodeName();
                    }
                    push();
                }
            });
            push();
            web.loadUrl(HOME);   // dopo il lettore: la pagina deve sapere se una radio sta già suonando
        }, getMainExecutor());
        main.postDelayed(tick, 1000);
    }

    private final Runnable tick = new Runnable() {
        @Override public void run() {
            if (player != null && player.isPlaying()) push();
            main.postDelayed(this, 1000);
        }
    };

    /** Racconta alla pagina a che punto è il lettore. */
    private void push() {
        if (player == null) return;
        JSONObject s = new JSONObject();
        try {
            MediaItem item = player.getCurrentMediaItem();
            s.put("url", item == null ? "" : item.mediaId);
            s.put("wants", player.getPlayWhenReady() && player.getPlaybackState() != Player.STATE_IDLE);
            s.put("playing", player.isPlaying());
            s.put("ready", player.getPlaybackState() == Player.STATE_READY);
            s.put("ended", player.getPlaybackState() == Player.STATE_ENDED);
            s.put("pos", player.getCurrentPosition() / 1000.0);
            long d = player.getDuration();
            s.put("dur", d == C.TIME_UNSET || player.isCurrentMediaItemLive() ? 0 : d / 1000.0);
            s.put("rate", player.getPlaybackParameters().speed);
            s.put("volume", player.getVolume());
            s.put("error", error);
        } catch (JSONException e) { return; }
        state = s.toString();
        web.evaluateJavascript("window.__lettore&&__lettore(" + state + ")", null);
    }

    /** Comandi della pagina: arrivano in un altro thread, il lettore si usa solo da quello principale. */
    private class Bridge {
        private void run(Runnable r) { main.post(() -> { if (player != null) { r.run(); push(); } }); }
        @JavascriptInterface public String state() { return state; }
        @JavascriptInterface public void load(String url, String title, String artist) {
            run(() -> {
                String safe = url.startsWith("http://") ? "https://" + url.substring(7) : url;
                if (!safe.startsWith("https://")) return;
                error = "";
                player.setMediaItem(new MediaItem.Builder().setUri(safe).setMediaId(url)
                        .setMediaMetadata(new MediaMetadata.Builder().setTitle(title).setArtist(artist).build()).build());
            });
        }
        @JavascriptInterface public void play() {
            run(() -> {
                // una diretta ferma da tempo riparte da adesso, non da dov'era
                if (player.getPlaybackState() != Player.STATE_READY || player.isCurrentMediaItemLive()) {
                    if (player.isCurrentMediaItemLive()) player.seekToDefaultPosition();
                    error = "";
                    player.prepare();
                }
                player.play();
            });
        }
        @JavascriptInterface public void pause() { run(() -> player.pause()); }
        @JavascriptInterface public void stop() { run(() -> { player.stop(); player.clearMediaItems(); }); }
        @JavascriptInterface public void seek(double sec) { run(() -> player.seekTo((long) (sec * 1000))); }
        @JavascriptInterface public void rate(double r) { run(() -> player.setPlaybackSpeed((float) r)); }
        @JavascriptInterface public void volume(double v) { run(() -> player.setVolume((float) v)); }
        @JavascriptInterface public void about(String title, String artist) {
            run(() -> {
                MediaItem item = player.getCurrentMediaItem();
                if (item == null) return;
                player.replaceMediaItem(player.getCurrentMediaItemIndex(), item.buildUpon()
                        .setMediaMetadata(new MediaMetadata.Builder().setTitle(title).setArtist(artist).build()).build());
            });
        }
    }

    /** Le pagine stanno nell'app (con la modalità TV), i dati arrivano dal sito pubblicato. */
    private class Pages extends WebViewClient {
        @Override public WebResourceResponse shouldInterceptRequest(WebView v, WebResourceRequest req) {
            Uri u = req.getUrl();
            String path = u.getPath();
            if (!HOST.equals(u.getHost()) || path == null || !path.startsWith(BASE)) return null;
            String file = path.substring(BASE.length());
            if (file.isEmpty() || file.endsWith("/")) file += "index.html";
            String type = TYPES.get(file.substring(file.lastIndexOf('.') + 1));
            if (type == null || file.contains("..")) return null;
            try {
                InputStream in = getAssets().open("sito/" + file);
                // tutte le pagine caricano tv.js per primo: il lettore dell'app si aggiunge in fondo
                if (file.equals("tv.js")) in = new SequenceInputStream(in, getAssets().open("lettore.js"));
                return new WebResourceResponse(type, "utf-8", in);
            }
            catch (IOException e) { return null; }
        }

        @Override public boolean shouldOverrideUrlLoading(WebView v, WebResourceRequest req) {
            Uri u = req.getUrl();
            if ("https".equals(u.getScheme()) && HOST.equals(u.getHost()) && String.valueOf(u.getPath()).startsWith(BASE)) return false;
            if (!req.isForMainFrame()) return false;
            open(u);
            return true;
        }
    }

    private void open(Uri u) {
        try {
            if ("intent".equals(u.getScheme())) {
                // solo i collegamenti a RaiPlay preparati da tv.js: si tiene l'indirizzo, non il resto dell'intent
                Uri rai = u.buildUpon().scheme("https").fragment(null).build();
                if ("www.raiplay.it".equals(rai.getHost())) startActivity(new Intent(Intent.ACTION_VIEW, rai).setPackage(RAIPLAY));
            } else if ("https".equals(u.getScheme())) startActivity(new Intent(Intent.ACTION_VIEW, u));
        } catch (ActivityNotFoundException e) {
            android.widget.Toast.makeText(this, "Nessuna app può aprire questo collegamento", android.widget.Toast.LENGTH_LONG).show();
        }
    }

    @Override public boolean dispatchKeyEvent(KeyEvent e) {
        String js = null;
        switch (e.getKeyCode()) {
            case KeyEvent.KEYCODE_MEDIA_PLAY_PAUSE: js = "tasto('pausa')"; break;
            case KeyEvent.KEYCODE_MEDIA_FAST_FORWARD: case KeyEvent.KEYCODE_MEDIA_NEXT: js = "tasto('avanti')"; break;
            case KeyEvent.KEYCODE_MEDIA_REWIND: case KeyEvent.KEYCODE_MEDIA_PREVIOUS: js = "tasto('indietro')"; break;
            case KeyEvent.KEYCODE_BACK:
                if (e.getAction() == KeyEvent.ACTION_UP) { if (web.canGoBack()) web.goBack(); else moveTaskToBack(true); }
                return true;
            default: return super.dispatchKeyEvent(e);
        }
        if (e.getAction() == KeyEvent.ACTION_DOWN && e.getRepeatCount() == 0) web.evaluateJavascript("window.__lettore&&__lettore." + js, null);
        return true;
    }

    @Override protected void onDestroy() {
        main.removeCallbacksAndMessages(null);
        MediaController.releaseFuture(connecting);
        web.destroy();
        super.onDestroy();
    }
}
