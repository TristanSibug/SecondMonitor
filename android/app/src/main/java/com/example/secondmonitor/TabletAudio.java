package com.example.secondmonitor;

import android.media.AudioFormat;
import android.media.AudioManager;
import android.media.AudioTrack;
import android.os.SystemClock;
import java.io.DataInputStream;
import java.io.IOException;
import java.util.concurrent.ArrayBlockingQueue;

// Keep audio playback off the video reader. Reuse blocks and discard late
// audio, including any buffered data from a connection that has just ended.
final class TabletAudio implements Runnable {
    private static final class Block {
        final byte[] data = new byte[StreamState.MAX_AUDIO];
        int length;
        long due;
    }
    private final ArrayBlockingQueue<Block> pending = new ArrayBlockingQueue<>(40);
    private final ArrayBlockingQueue<Block> spare = new ArrayBlockingQueue<>(42);
    private final StreamState.InputQueue replies;
    private final Thread player = new Thread(this,"tablet-audio");
    private volatile boolean stopped;
    private boolean started;
    private final byte[] discard = new byte[StreamState.MAX_AUDIO];

    TabletAudio(StreamState.InputQueue replies) { this.replies = replies; }

    void read(DataInputStream in, int length, int delay) throws IOException {
        if (stopped) { in.readFully(discard,0,length); return; }
        Block block = spare.poll();
        if (block == null && pending.remainingCapacity()==0) block = pending.poll();
        if (block == null) block = new Block();
        in.readFully(block.data,0,length);
        block.length = length;
        block.due = SystemClock.elapsedRealtime()+delay;
        if (stopped) return;
        pending.offer(block);
        if (!started) { started=true; player.start(); }
    }

    void close() {
        stopped = true;
        player.interrupt();
        pending.clear();
    }

    @Override public void run() {
        AudioTrack track = null;
        try {
            int min = AudioTrack.getMinBufferSize(48000,AudioFormat.CHANNEL_OUT_STEREO,AudioFormat.ENCODING_PCM_16BIT);
            if (min <= 0) throw new IllegalStateException();
            track = new AudioTrack(AudioManager.STREAM_MUSIC,48000,AudioFormat.CHANNEL_OUT_STEREO,
                AudioFormat.ENCODING_PCM_16BIT,Math.max(min,11520),AudioTrack.MODE_STREAM);
            if (track.getState()!=AudioTrack.STATE_INITIALIZED) throw new IllegalStateException();
            track.play();
            while (!stopped) {
                Block block = pending.take();
                long wait = block.due-SystemClock.elapsedRealtime();
                if (wait > 0) Thread.sleep(wait);
                if (!stopped && SystemClock.elapsedRealtime()-block.due < 120) {
                    int offset = 0;
                    while (!stopped && offset < block.length) {
                        int written = track.write(block.data,offset,block.length-offset);
                        if (written <= 0) throw new IllegalStateException();
                        offset += written;
                    }
                }
                spare.offer(block);
            }
        } catch (InterruptedException ended) {
            Thread.currentThread().interrupt();
        } catch (RuntimeException unsupported) {
            if (!stopped) replies.offer("AUDIO FAILED\n");
        } finally {
            stopped = true;
            if (track != null) {
                try { track.pause(); track.flush(); } catch (IllegalStateException ignored) {}
                track.release();
            }
        }
    }
}
