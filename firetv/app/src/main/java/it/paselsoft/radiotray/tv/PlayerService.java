package it.paselsoft.radiotray.tv;

import android.app.PendingIntent;
import android.content.Intent;
import androidx.annotation.OptIn;
import androidx.media3.common.AudioAttributes;
import androidx.media3.common.C;
import androidx.media3.common.util.UnstableApi;
import androidx.media3.exoplayer.ExoPlayer;
import androidx.media3.session.MediaSession;
import androidx.media3.session.MediaSessionService;

/** Il lettore: vive in un servizio, così la radio continua anche dalla Home. */
@OptIn(markerClass = UnstableApi.class)
public class PlayerService extends MediaSessionService {
    private MediaSession session;

    @Override public void onCreate() {
        super.onCreate();
        ExoPlayer player = new ExoPlayer.Builder(this)
                // con il focus audio la radio si ferma da sola quando un'altra app fa partire un video
                .setAudioAttributes(new AudioAttributes.Builder().setUsage(C.USAGE_MEDIA)
                        .setContentType(C.AUDIO_CONTENT_TYPE_MUSIC).build(), true)
                .setWakeMode(C.WAKE_MODE_NETWORK)
                .build();
        session = new MediaSession.Builder(this, player)
                .setSessionActivity(PendingIntent.getActivity(this, 0, new Intent(this, MainActivity.class), PendingIntent.FLAG_IMMUTABLE))
                .build();
    }

    @Override public MediaSession onGetSession(MediaSession.ControllerInfo controller) { return session; }

    @Override public void onTaskRemoved(Intent rootIntent) {
        if (!session.getPlayer().getPlayWhenReady()) stopSelf();
    }

    @Override public void onDestroy() {
        session.getPlayer().release();
        session.release();
        super.onDestroy();
    }
}
