package com.example.secondmonitor;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.SharedPreferences;
import android.content.pm.ActivityInfo;
import android.graphics.Color;
import android.media.MediaCodec;
import android.media.MediaFormat;
import android.media.MediaCodecInfo;
import android.media.MediaCodecList;
import android.os.Build;
import android.os.Bundle;
import android.os.SystemClock;
import android.view.*;
import android.widget.*;
import java.io.*;
import java.net.*;
import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.util.HashSet;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.atomic.AtomicInteger;

public class MainActivity extends Activity implements SurfaceHolder.Callback {
    private final ExecutorService workers = Executors.newSingleThreadExecutor();
    private final HashSet<Integer> fingers = new HashSet<>();
    private final boolean[] penContacts = new boolean[32];
    private SharedPreferences prefs;
    private FrameLayout root;
    private SurfaceView surface;
    private TextView notice, stats;
    private boolean resumed, ready, streamed, testing;
    private int videoWidth, videoHeight;
    private long waitingSince, statsSince;
    private volatile Connection current;
    private String issue;
    private int decoderAttempt;

    private static long now() { return SystemClock.elapsedRealtime(); }
    private int dp(int n) { return Math.round(n * getResources().getDisplayMetrics().density); }

    private TextView tag(int gravity) {
        TextView label = new TextView(this);
        label.setTextColor(Color.WHITE);
        label.setBackgroundColor(0xcc182332);
        label.setPadding(dp(16), dp(8), dp(16), dp(8));
        label.setVisibility(View.GONE);
        FrameLayout.LayoutParams p = new FrameLayout.LayoutParams(-2, -2, gravity);
        p.topMargin = p.bottomMargin = dp(16);
        root.addView(label, p);
        return label;
    }

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        prefs = getPreferences(MODE_PRIVATE);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        root = new FrameLayout(this);
        root.setBackgroundColor(Color.BLACK);
        surface = new SurfaceView(this);
        surface.getHolder().addCallback(this);
        surface.setOnTouchListener((view, event) -> { touch(event); return true; });
        surface.setOnHoverListener((view,event) -> {
            if (event.getToolType(0) != MotionEvent.TOOL_TYPE_STYLUS || !prefs.getBoolean("pressure",true))
                return false;
            if (event.getActionMasked() == MotionEvent.ACTION_HOVER_MOVE ||
                event.getActionMasked() == MotionEvent.ACTION_HOVER_EXIT) touch(event);
            return true;
        });
        root.addView(surface);
        notice = tag(Gravity.TOP | Gravity.CENTER_HORIZONTAL);
        stats = tag(Gravity.BOTTOM | Gravity.CENTER_HORIZONTAL);
        root.addOnLayoutChangeListener((v,l,t,r,b,ol,ot,or,ob) -> {
            if (r-l != or-ol || b-t != ob-ot) layoutVideo();
        });
        setContentView(root);
        applyOptions();
        if (Build.VERSION.SDK_INT >= 33)
            getOnBackInvokedDispatcher().registerOnBackInvokedCallback(0, this::options);
    }

    private void layoutVideo() {
        int w = root.getWidth(), h = root.getHeight();
        if (videoWidth <= 0 || w <= 0 || h <= 0) return;
        int[] size = StreamState.scaledSize(w,h,videoWidth,videoHeight,prefs.getInt("scale",1));
        FrameLayout.LayoutParams old = (FrameLayout.LayoutParams)surface.getLayoutParams();
        if (old.width != size[0] || old.height != size[1])
            surface.setLayoutParams(new FrameLayout.LayoutParams(size[0],size[1],Gravity.CENTER));
    }

    private void immersive() {
        if (Build.VERSION.SDK_INT >= 30 && getWindow().getInsetsController() != null) {
            WindowInsetsController controller = getWindow().getInsetsController();
            controller.setSystemBarsBehavior(WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE);
            controller.hide(WindowInsets.Type.systemBars());
        } else surface.setSystemUiVisibility(View.SYSTEM_UI_FLAG_FULLSCREEN |
                View.SYSTEM_UI_FLAG_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY |
                View.SYSTEM_UI_FLAG_LAYOUT_STABLE | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN |
                View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION);
    }

    @Override public void onBackPressed() { options(); }

    private void options() {
        if (testing) { testing = false; stats.setVisibility(View.GONE); return; }
        releaseTouches();
        String[] keys = {"displayOnly", "keep", "fps", "portrait", "pen", "pressure", "keyboard"};
        String[] labels = {"Display only", "Keep waiting after disconnect", "Show video statistics",
                "Portrait orientation", "Stylus only (ignore fingers)",
                "Stylus pressure and hover (new PC app)", "Forward external keyboard text"};
        boolean[] selected = new boolean[keys.length];
        for (int i=0; i<keys.length; i++) selected[i] = prefs.getBoolean(keys[i], keys[i].equals("pressure"));
        AlertDialog dialog = new AlertDialog.Builder(this).setTitle("Second Monitor")
            .setMultiChoiceItems(labels, selected, (d,i,value) -> {
                prefs.edit().putBoolean(keys[i], value).apply();
                applyOptions();
            })
            .setNeutralButton("Display", (d,i) -> displayOptions())
            .setNegativeButton("Exit", (d,i) -> finishAndRemoveTask())
            .setPositiveButton("Done", null).create();
        dialog.setOnDismissListener(d -> immersive());
        dialog.show();
    }

    private SeekBar offsetSlider(LinearLayout parent, String axis) {
        TextView label = new TextView(this);
        SeekBar value = new SeekBar(this);
        value.setMax(100);
        value.setProgress(50 + prefs.getInt(axis,0));
        value.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener() {
            public void onStartTrackingTouch(SeekBar bar) {}
            public void onStopTrackingTouch(SeekBar bar) {}
            public void onProgressChanged(SeekBar bar,int n,boolean user) {
                label.setText("Touch "+axis+" offset  "+(n-50)+" px");
            }
        });
        label.setText("Touch "+axis+" offset  "+(value.getProgress()-50)+" px");
        parent.addView(label);
        parent.addView(value);
        return value;
    }

    private void displayOptions() {
        LinearLayout panel = new LinearLayout(this);
        panel.setOrientation(LinearLayout.VERTICAL);
        panel.setPadding(dp(20),dp(8),dp(20),dp(8));
        TextView label = new TextView(this);
        label.setText("Brightness (0 follows system)");
        panel.addView(label);
        SeekBar slider = new SeekBar(this);
        slider.setProgress(prefs.getInt("brightness", 0));
        panel.addView(slider);
        SeekBar xOffset = offsetSlider(panel,"X");
        SeekBar yOffset = offsetSlider(panel,"Y");
        ScrollView scroll = new ScrollView(this);
        scroll.addView(panel);
        Runnable save = () -> {
            prefs.edit().putInt("brightness", slider.getProgress())
                .putInt("X",xOffset.getProgress()-50).putInt("Y",yOffset.getProgress()-50).apply();
            applyOptions();
        };
        new AlertDialog.Builder(this).setTitle("Video scaling").setView(scroll)
            .setSingleChoiceItems(new String[]{"Stretch", "Fit", "Fill"}, prefs.getInt("scale",1),
                (d,i) -> { prefs.edit().putInt("scale",i).apply(); layoutVideo(); })
            .setNeutralButton("Test touch", (d,i) -> {
                save.run();
                testing = true;
                stats.setText("Touch the video to test coordinates. Back to finish.");
                stats.setVisibility(View.VISIBLE);
            })
            .setPositiveButton("Apply", (d,i) -> save.run()).setOnDismissListener(d -> immersive()).show();
    }

    private void applyOptions() {
        setRequestedOrientation(prefs.getBoolean("portrait",false) ?
            ActivityInfo.SCREEN_ORIENTATION_SENSOR_PORTRAIT : ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE);
        WindowManager.LayoutParams p = getWindow().getAttributes();
        int level = prefs.getInt("brightness",0);
        p.screenBrightness = level == 0 ? -1f : level/100f;
        getWindow().setAttributes(p);
        if (!prefs.getBoolean("fps",false)) stats.setVisibility(View.GONE);
    }

    @Override protected void onResume() {
        super.onResume();
        immersive();
        resumed = true;
        start();
    }
    @Override protected void onPause() { resumed = false; stop(); super.onPause(); }
    @Override protected void onDestroy() { workers.shutdownNow(); super.onDestroy(); }
    @Override public void surfaceCreated(SurfaceHolder h) { ready = true; start(); }
    @Override public void surfaceChanged(SurfaceHolder h, int format, int w, int height) {}
    @Override public void surfaceDestroyed(SurfaceHolder h) { ready = false; stop(); }

    // Only the UI thread changes ownership. Serialize codec teardown and creation.
    private void start() {
        if (!resumed || !ready || current != null) return;
        waitingSince = now();
        issue = null;
        connect();
        root.postDelayed(check, 500);
    }
    private void stop() {
        root.removeCallbacks(check);
        root.removeCallbacks(retry);
        testing = false;
        Connection old = current;
        current = null;
        if (old != null) old.close();
        fingers.clear();
        notice.setVisibility(View.GONE);
        stats.setVisibility(View.GONE);
    }
    private final Runnable retry = this::connect;
    private void connect() {
        if (!ready || !resumed || current != null || isFinishing()) return;
        Connection next = new Connection();
        current = next;
        statsSince = now();
        workers.execute(next);
    }

    private final Runnable check = new Runnable() {
        @Override public void run() {
            long time = now();
            Connection c = current;
            if (c != null && time-c.lastFrame >= StreamState.STALL_MS) {
                if (c.received && !c.playing) c.codecError = true;
                c.close();
            }
            if (waitingSince != 0) {
                StreamState.Notice state = StreamState.notice(streamed, time-waitingSince, prefs.getBoolean("keep",false));
                if (state == StreamState.Notice.CLOSE) { stop(); finishAndRemoveTask(); return; }
                if (state != StreamState.Notice.NONE) {
                    notice.setText(state == StreamState.Notice.RECONNECTING ? getString(R.string.reconnecting_to_pc)
                        : issue != null ? issue : getString(R.string.waiting_for_pc));
                    notice.setVisibility(View.VISIBLE);
                }
            } else if (c != null && time-statsSince >= 1000 && !testing && prefs.getBoolean("fps",false)) {
                int fps = (int)(c.frames.getAndSet(0)*1000L/(time-statsSince));
                statsSince = time;
                stats.setText(videoWidth+" × "+videoHeight+"   "+fps+" FPS   "+c.dropped.get()+" skipped");
                stats.setVisibility(View.VISIBLE);
            }
            root.postDelayed(this,500);
        }
    };

    private final class Connection implements Runnable {
        final Socket socket = new Socket();
        final StreamState.InputQueue queue = new StreamState.InputQueue();
        final AtomicInteger frames = new AtomicInteger(), dropped = new AtomicInteger();
        volatile long lastFrame = now();
        volatile boolean playing, received;
        final TabletAudio audio = new TabletAudio(queue);
        final StreamState.FrameHeader header = new StreamState.FrameHeader();
        volatile StreamState.Probe probe;
        boolean goodbye;
        volatile boolean codecError;

        void close() {
            audio.close();
            queue.close();
            try { socket.close(); } catch (IOException ignored) {}
        }
        void writeInput() {
            try {
                OutputStream out = socket.getOutputStream();
                String batch;
                while ((batch = queue.take()) != null) out.write(batch.getBytes(StandardCharsets.US_ASCII));
            } catch (IOException | InterruptedException e) { close(); }
        }

        // Optional reverse-channel telemetry. Older PCs ignore unknown input lines.
        int decoderLimit(MediaCodec decoder, int width, int height) {
            try {
                MediaCodecInfo.VideoCapabilities video = decoder.getCodecInfo()
                    .getCapabilitiesForType("video/avc").getVideoCapabilities();
                double limit = video.getSupportedFrameRatesFor(width,height).getUpper();
                if (Build.VERSION.SDK_INT >= 23) {
                    android.util.Range<Double> measured = video.getAchievableFrameRatesFor(width,height);
                    if (measured != null) limit = Math.min(limit,measured.getUpper());
                }
                float refresh = getWindowManager().getDefaultDisplay().getRefreshRate();
                return (int)Math.min(240,Math.round(Math.min(limit,refresh)));
            } catch (RuntimeException unsupported) { return 0; }
        }

        void drain(MediaCodec decoder, int width, int height) {
            int limit = decoderLimit(decoder,width,height);
            int count = 0, presented = 0, previousDrops = 0;
            long since = 0;
            MediaCodec.BufferInfo info = new MediaCodec.BufferInfo();
            try {
                while (!socket.isClosed()) {
                    int index = decoder.dequeueOutputBuffer(info, 10000);
                    if (index < 0) continue;
                    long renderedPts = info.presentationTimeUs;
                    int next;
                    while (!socket.isClosed() && (next = decoder.dequeueOutputBuffer(info,0)) >= 0) {
                        decoder.releaseOutputBuffer(index,false);
                        dropped.incrementAndGet();
                        index = next;
                        renderedPts = info.presentationTimeUs;
                    }
                    decoder.releaseOutputBuffer(index,true);
                    StreamState.Probe marker = probe;
                    if (marker != null && marker.pts == renderedPts)
                        queue.telemetry("FRAME "+marker.id+"\n");
                    lastFrame = now();
                    frames.incrementAndGet();
                    presented++;
                    if (since == 0) since = lastFrame;
                    else count++;
                    if (lastFrame-since >= 3000) {
                        int fps = Math.round(count*1000f/(lastFrame-since));
                        int total = dropped.get();
                        queue.decoderReport(width,height,limit,fps,total-previousDrops,presented);
                        presented = 0;
                        previousDrops = total;
                        count = 0;
                        since = lastFrame;
                    }
                    if (!playing) {
                        playing = true;
                        runOnUiThread(() -> {
                            if (current != this || socket.isClosed()) return;
                            videoWidth = width;
                            videoHeight = height;
                            layoutVideo();
                            streamed = true;
                            waitingSince = 0;
                            notice.setVisibility(View.GONE);
                        });
                    }
                }
            } catch (RuntimeException e) { codecError = true; close(); }
        }
        @Override public void run() {
            MediaCodec decoder = null;
            Thread output = null;
            try {
                socket.connect(new InetSocketAddress("127.0.0.1",7777),2000);
                socket.setTcpNoDelay(true);
                socket.setSoTimeout(StreamState.STALL_MS);
                DataInputStream in = new DataInputStream(new BufferedInputStream(socket.getInputStream(),256*1024));
                int width = in.readInt(), height = in.readInt();
                StreamState.dimensions(width,height);
                queue.offer("HELLO 1\nAUDIO 1\n"); // Old PCs ignore this line and still receive T messages.
                new Thread(this::writeInput,"tablet-input").start();
                byte[] data = new byte[256*1024];
                while (!socket.isClosed()) {
                    int length = header.read(in);
                    if (length == StreamState.AUDIO) {
                        audio.read(in,header.audioBytes,header.audioDelay);
                        continue;
                    }
                    if (length == -1) { goodbye = true; break; }
                    if (length > data.length) data = new byte[length];
                    in.readFully(data,0,length);
                    received = true;
                    if (decoder == null) {
                        try { decoder = createDecoder(data,length,width,height); }
                        catch (IOException e) { codecError = true; throw e; }
                        MediaCodec active = decoder;
                        output = new Thread(() -> drain(active,width,height),"tablet-video");
                        output.start();
                    }
                    int index;
                    do {
                        if (socket.isClosed()) return;
                        index = decoder.dequeueInputBuffer(10000);
                    } while (index < 0);
                    ByteBuffer input = decoder.getInputBuffer(index);
                    if (input == null || input.capacity() < length) { codecError = true; return; }
                    input.clear();
                    input.put(data,0,length);
                    long pts = System.nanoTime()/1000;
                    if (header.sample > 0) probe = new StreamState.Probe(pts,header.sample);
                    decoder.queueInputBuffer(index,0,length,pts,0);
                }
            } catch (IOException e) {
                // A missing tunnel, interrupted frame or unplugged cable triggers retry.
            } catch (RuntimeException e) { codecError = true; }
            finally {
                close();
                if (output != null) try { output.join(500); } catch (InterruptedException ignored) {}
                if (decoder != null) {
                    try { decoder.stop(); } catch (RuntimeException ignored) {}
                    try { decoder.release(); } catch (RuntimeException ignored) {}
                }
                runOnUiThread(() -> {
                    if (current != this) return;
                    current = null;
                    fingers.clear();
                    if (goodbye) { stop(); finishAndRemoveTask(); return; }
                    if (waitingSince == 0) waitingSince = now();
                    if (codecError) {
                        decoderAttempt++;
                        issue = "Video unavailable. Try a lower resolution on Windows.";
                    }
                    if (!testing) stats.setVisibility(View.GONE);
                    root.postDelayed(retry, 750);
                });
            }
        }
    }
    private MediaCodec createDecoder(byte[] picture, int length, int width, int height)
            throws IOException {

        MediaFormat format = MediaFormat.createVideoFormat("video/avc", width, height);

        // Allow big pictures (the first full picture can be large)
        format.setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, Math.max(length, 1024 * 1024));

        byte[] sps = null;
        byte[] pps = null;

        // Walk through the picture looking for "start codes" (00 00 01) that begin each block.
        int i = 0;
        while (i + 3 < length) {
            if (picture[i] == 0 && picture[i + 1] == 0 && picture[i + 2] == 1) {
                int nalStart = i + 3; // first byte of the block (its header)

                // Find where this block ends = where the next start code begins
                int j = nalStart;
                boolean found = false;
                while (j + 2 < length) {
                    if (picture[j] == 0 && picture[j + 1] == 0 && picture[j + 2] == 1) {
                        found = true;
                        break;
                    }
                    j++;
                }
                int nalEnd = found ? j : length;

                // Cut off zero bytes that belong to the next 4-byte start code
                while (nalEnd > nalStart && picture[nalEnd - 1] == 0) {
                    nalEnd--;
                }

                // The low 5 bits of the header say what kind of block it is: 7 = SPS, 8 = PPS
                int type = picture[nalStart] & 0x1F;
                if (type == 7 && sps == null) {
                    sps = withStartCode(picture, nalStart, nalEnd);
                } else if (type == 8 && pps == null) {
                    pps = withStartCode(picture, nalStart, nalEnd);
                }

                i = nalEnd; // continue after this block
            } else {
                i++;
            }
        }

        // Give them to the decoder under the names it expects
        if (sps != null) format.setByteBuffer("csd-0", ByteBuffer.wrap(sps));
        if (pps != null) format.setByteBuffer("csd-1", ByteBuffer.wrap(pps));

        // Create the decoder and tell it to draw directly onto our SurfaceView
        // Retry a different registered AVC decoder after a codec failure.
        java.util.ArrayList<String> choices = new java.util.ArrayList<>();
        for (MediaCodecInfo info : new MediaCodecList(MediaCodecList.REGULAR_CODECS).getCodecInfos()) {
            if (info.isEncoder()) continue;
            for (String type : info.getSupportedTypes()) {
                if ("video/avc".equalsIgnoreCase(type)) choices.add(info.getName());
            }
        }
        MediaCodec codec = choices.isEmpty() ? MediaCodec.createDecoderByType("video/avc")
            : MediaCodec.createByCodecName(choices.get(decoderAttempt % choices.size()));
        try {
            codec.configure(format, surface.getHolder().getSurface(), null, 0);
            codec.start();
            return codec;
        } catch (RuntimeException e) { codec.release(); throw e; }
    }

    // Copies one block and puts the 4-byte start code (00 00 00 01) in front of it
    private static byte[] withStartCode(byte[] data, int from, int to) {
        byte[] out = new byte[4 + (to - from)];
        out[3] = 1;
        System.arraycopy(data, from, out, 4, to - from);
        return out;
    }

    // ------------------------------------------------------------------
    private void releaseTouches() {
        Connection c = current;
        // A cancelled gesture must release the PC contact at its last location.
        if (c != null && !fingers.isEmpty()) {
            StringBuilder batch = new StringBuilder();
            for (int id : fingers) batch.append(penContacts[id] ? "P U " : "T U ").append(id)
                .append(' ').append(last[id]).append(penContacts[id] ? " 0\n" : "\n");
            if (!c.queue.offer(batch.toString())) c.close();
        }
        fingers.clear();
    }
    private final String[] last = new String[32];

    @Override public boolean onKeyDown(int code, KeyEvent event) {
        Connection c = current;
        int ch = event.getUnicodeChar();
        if (c != null && c.playing && !testing && prefs.getBoolean("keyboard",false) &&
                !prefs.getBoolean("displayOnly",false) && event.getDevice() != null &&
                !event.getDevice().isVirtual() && event.getDevice().getKeyboardType() == InputDevice.KEYBOARD_TYPE_ALPHABETIC &&
                ch >= 32 && ch <= 65535 && !Character.isISOControl(ch)) {
            if (!c.queue.offer("K "+ch+"\n")) c.close();
            return true;
        }
        return super.onKeyDown(code,event);
    }

    private void touch(MotionEvent event) {
        Connection c = current;
        if (c == null || !c.playing || surface.getWidth()==0 || surface.getHeight()==0) return;
        int action = event.getActionMasked();
        if (action == MotionEvent.ACTION_CANCEL) { releaseTouches(); return; }
        boolean hover = action == MotionEvent.ACTION_HOVER_MOVE || action == MotionEvent.ACTION_HOVER_EXIT;
        boolean move = action == MotionEvent.ACTION_MOVE;
        boolean down = action == MotionEvent.ACTION_DOWN || action == MotionEvent.ACTION_POINTER_DOWN;
        if (!hover && !move && !down && action != MotionEvent.ACTION_UP && action != MotionEvent.ACTION_POINTER_UP) return;
        StringBuilder batch = new StringBuilder();
        for (int i=0; i<event.getPointerCount(); i++) {
            if (!move && i != event.getActionIndex()) continue;
            int id = event.getPointerId(i);
            if (id < 0 || id >= last.length) continue;
            float x = StreamState.coordinate(event.getX(i),surface.getWidth(),prefs.getInt("X",0));
            float y = StreamState.coordinate(event.getY(i),surface.getHeight(),prefs.getInt("Y",0));
            if (testing) {
                stats.setText("Contact "+id+"   "+Math.round(x*(videoWidth-1))+", "+Math.round(y*(videoHeight-1)));
                continue;
            }
            if (prefs.getBoolean("displayOnly",false)) continue;
            if (hover) {
                if (c.header.acknowledged && fingers.isEmpty() && !c.queue.offer(
                    (action == MotionEvent.ACTION_HOVER_EXIT ? "P E " : "P H ")+id+" "+x+" "+y+" 0\n")) c.close();
                return;
            }
            if (down) {
                if (prefs.getBoolean("pen",false) && event.getToolType(i)!=MotionEvent.TOOL_TYPE_STYLUS) continue;
                // Keep the contact type stable even if negotiation finishes mid-stroke.
                penContacts[id] = StreamState.sendPen(c.header.acknowledged,prefs.getBoolean("pressure",true),
                    event.getToolType(i)==MotionEvent.TOOL_TYPE_STYLUS);
                fingers.add(id);
            } else if (!fingers.contains(id)) continue;
            if (!move && !down) fingers.remove(id);
            last[id] = x+" "+y;
            boolean pressure = penContacts[id];
            batch.append(pressure ? "P " : "T ").append(move ? 'M' : down ? 'D' : 'U').append(' ').append(id)
                .append(' ').append(last[id]);
            if (pressure) batch.append(' ').append(Math.max(0,Math.min(1024,Math.round(event.getPressure(i)*1024))));
            batch.append('\n');
        }
        if (batch.length()>0 && !c.queue.offer(batch.toString())) c.close();
    }
}
