package test.accretion.game;

import android.os.Bundle;
import android.view.WindowManager;
import android.webkit.RenderProcessGoneDetail;
import android.webkit.WebView;
import androidx.activity.EdgeToEdge;
import androidx.activity.OnBackPressedCallback;
import androidx.core.view.WindowCompat;
import androidx.core.view.WindowInsetsCompat;
import androidx.core.view.WindowInsetsControllerCompat;
import com.getcapacitor.BridgeActivity;
import com.getcapacitor.WebViewListener;

/** The web game, full screen. The page itself is www/index.html, made by build.py. */
public class MainActivity extends BridgeActivity {

    // The game's own menu opens and closes with Escape. Says whether it was open already.
    private static final String BACK =
        "(() => { const open = document.body.classList.contains('menu');" +
        " if (!open) window.dispatchEvent(new KeyboardEvent('keydown', { code: 'Escape' })); return open; })()";

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        EdgeToEdge.enable(this);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON); // steering is a resting thumb, which a phone may take for nobody there

        // Back brings out the game's buttons, and leaves the game only from there
        getOnBackPressedDispatcher().addCallback(this, new OnBackPressedCallback(true) {
            @Override
            public void handleOnBackPressed() {
                if (getBridge() == null) { moveTaskToBack(true); return; }
                getBridge().getWebView().evaluateJavascript(BACK, open -> { if (!"false".equals(open)) moveTaskToBack(true); });
            }
        });

        // Android may stop the page's process to free memory. Unanswered, that closes the app; this starts the page again, in the place it kept.
        if (getBridge() != null) getBridge().addWebViewListener(new WebViewListener() {
            @Override
            public boolean onRenderProcessGone(WebView view, RenderProcessGoneDetail detail) {
                view.post(MainActivity.this::recreate);
                return true;
            }
        });
    }

    @Override
    public void onWindowFocusChanged(boolean hasFocus) {
        super.onWindowFocusChanged(hasFocus);
        if (!hasFocus) return; // the system's bars come back with every dialog
        WindowInsetsControllerCompat bars = WindowCompat.getInsetsController(getWindow(), getWindow().getDecorView());
        bars.setSystemBarsBehavior(WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE);
        bars.hide(WindowInsetsCompat.Type.systemBars());
    }
}
