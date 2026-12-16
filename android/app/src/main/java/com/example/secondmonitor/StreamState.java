package com.example.secondmonitor;

import java.io.IOException;
import java.util.ArrayDeque;

/** Protocol and recovery rules independent of Android UI and decoder APIs. */
final class StreamState {
    // These control words are valid only after this client offers HELLO 1.
    static final int FEATURES = -2, TIMED_FRAME = -3, AUDIO = -4, MAX_AUDIO = 9600;
    static final class FrameHeader {
        volatile boolean acknowledged;
        int sample, audioDelay, audioBytes;

        int read(java.io.DataInputStream in) throws IOException {
            int length = in.readInt();
            if (!acknowledged && length == FEATURES) {
                acknowledged = true;
                length = in.readInt();
            }
            sample = 0;
            if (acknowledged && length == AUDIO) {
                audioDelay = in.readInt();
                audioBytes = in.readInt();
                if (audioDelay < 0 || audioDelay > 500 || audioBytes < 4 || audioBytes > MAX_AUDIO || audioBytes%4 != 0)
                    throw new IOException("Invalid audio packet");
                return AUDIO;
            }
            if (acknowledged && length == TIMED_FRAME) {
                sample = in.readInt();
                if (sample <= 0) throw new IOException("Invalid frame marker");
                length = in.readInt();
            }
            return frameSize(length);
        }
    }

    static final class Probe {
        final long pts;
        final int id;
        Probe(long pts, int id) { this.pts = pts; this.id = id; }
    }

    static boolean sendPen(boolean acknowledged, boolean enabled, boolean stylus) {
        return acknowledged && enabled && stylus;
    }

    static final int MAX_FRAME = 20 * 1024 * 1024;
    static final int STALL_MS = 10000;
    enum Notice { NONE, WAITING, RECONNECTING, CLOSE }

    static Notice notice(boolean connectedBefore, long elapsed, boolean keepWaiting) {
        if (!keepWaiting && elapsed >= (connectedBefore ? 10000 : 70000)) return Notice.CLOSE;
        if (connectedBefore) return elapsed >= 3000 ? Notice.RECONNECTING : Notice.NONE;
        return elapsed >= 5000 ? Notice.WAITING : Notice.NONE;
    }

    static void dimensions(int w, int h) throws IOException {
        if (w <= 0 || h <= 0 || w > 8192 || h > 8192 || (long) w*h > 8192L*4320)
            throw new IOException("Invalid display size");
    }

    static int[] scaledSize(int w, int h, int videoWidth, int videoHeight, int mode) {
        if (mode == 0) return new int[]{w,h};
        double x = (double)w/videoWidth, y = (double)h/videoHeight;
        double scale = mode == 1 ? Math.min(x,y) : Math.max(x,y);
        return new int[]{Math.max(1,(int)Math.round(videoWidth*scale)),
                         Math.max(1,(int)Math.round(videoHeight*scale))};
    }

    static float coordinate(float pixel, int size, int offset) {
        return Math.max(0,Math.min(1,(pixel+offset)/Math.max(1,size-1)));
    }

    static int frameSize(int size) throws IOException {
        if (size != -1 && (size < 1 || size > MAX_FRAME)) throw new IOException("Bad frame size");
        return size;
    }

    // Only adjacent MOVE batches may replace each other. If transitions alone
    // exhaust capacity, disconnect so Windows releases all held contacts.
    static final class InputQueue {
        private final ArrayDeque<String> pending = new ArrayDeque<>();
        private boolean closed;
        private boolean move(String text) { return text.startsWith("T M ") || text.startsWith("P M ") || text.startsWith("P H "); }
        synchronized boolean offer(String batch) {
            if (closed) return false;
            if (move(batch) && !pending.isEmpty() && move(pending.peekLast()))
                pending.removeLast();
            if (pending.size() >= 64) { close(); return false; }
            pending.addLast(batch);
            notifyAll();
            return true;
        }
        void decoderReport(int width,int height,int limit,int fps,int dropped,int presented) {
            // Queue both lines together. Earlier PCs ignore SHOWN and still read CAP 1.
            telemetry("SHOWN "+presented+"\nCAP 1 "+width+" "+height+" "+limit+" "+fps+" "+dropped+"\n");
        }
        synchronized void telemetry(String line) {
            if (pending.isEmpty()) offer(line); // Never displace touch transitions.
        }
        synchronized String take() throws InterruptedException {
            while (!closed && pending.isEmpty()) wait();
            return pending.pollFirst();
        }
        synchronized void close() {
            closed = true;
            pending.clear();
            notifyAll();
        }
    }
}
