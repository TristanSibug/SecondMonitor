package com.example.secondmonitor;

import java.io.IOException;
import static com.example.secondmonitor.StreamState.*;
import static com.example.secondmonitor.StreamState.Notice.*;

public class StreamStateTest {
    static void check(boolean ok) { if (!ok) throw new AssertionError(); }
    public static void main(String[] args) throws Exception {
        check(notice(false,4999,false)==NONE && notice(false,5000,false)==WAITING);
        check(notice(false,70000,false)==CLOSE && notice(true,2999,false)==NONE);
        check(notice(true,3000,false)==RECONNECTING && notice(true,10000,false)==CLOSE);
        check(notice(true,100000,true)==RECONNECTING);
        dimensions(1920,1080);
        FrameHeader header = new FrameHeader();
        java.io.ByteArrayOutputStream bytes = new java.io.ByteArrayOutputStream();
        java.io.DataOutputStream wire = new java.io.DataOutputStream(bytes);
        for (int value : new int[]{123,FEATURES,TIMED_FRAME,7,321,555,-1}) wire.writeInt(value);
        java.io.DataInputStream in = new java.io.DataInputStream(new java.io.ByteArrayInputStream(bytes.toByteArray()));
        check(header.read(in)==123 && !header.acknowledged);
        check(header.read(in)==321 && header.acknowledged && header.sample==7);
        check(header.read(in)==555 && header.sample==0 && header.read(in)==-1);
        try {
            new FrameHeader().read(new java.io.DataInputStream(new java.io.ByteArrayInputStream(new byte[]{-1,-1,-1,-3})));
            throw new AssertionError();
        } catch (IOException expected) {}
        bytes.reset();
        for (int n : new int[]{FEATURES,AUDIO,150,4,0x01234567,321,-1}) wire.writeInt(n);
        header = new FrameHeader();
        in = new java.io.DataInputStream(new java.io.ByteArrayInputStream(bytes.toByteArray()));
        check(header.read(in)==AUDIO && header.audioDelay==150 && header.audioBytes==4);
        check(in.readInt()==0x01234567 && header.read(in)==321 && header.read(in)==-1);
        for (int[] input : new int[][]{{AUDIO,0,4},{FEATURES,AUDIO,0,0},{FEATURES,AUDIO,501,4},
                {FEATURES,AUDIO,-1,4},{FEATURES,AUDIO,0,3},{FEATURES,AUDIO,0,MAX_AUDIO+4}}) {
            bytes.reset();
            for (int n : input) wire.writeInt(n);
            try {
                new FrameHeader().read(new java.io.DataInputStream(new java.io.ByteArrayInputStream(bytes.toByteArray())));
                throw new AssertionError();
            } catch (IOException expected) {}
        }
        check(!sendPen(false,true,true) && !sendPen(true,false,true) &&
              !sendPen(true,true,false) && sendPen(true,true,true));
        check(java.util.Arrays.equals(scaledSize(1920,1200,1920,1080,1),new int[]{1920,1080}));
        check(java.util.Arrays.equals(scaledSize(1200,1920,1920,1080,1),new int[]{1200,675}));
        check(java.util.Arrays.equals(scaledSize(800,600,1920,1080,0),new int[]{800,600}));
        check(coordinate(799,800,0)==1 && coordinate(0,800,-10)==0 && coordinate(0,1,0)==0);
        InputQueue reports = new InputQueue();
        reports.offer("T D 1 0 0");
        reports.telemetry("ignored");
        check(reports.take().startsWith("T D"));
        reports.decoderReport(1280,800,60,57,7,172);
        check(reports.take().equals("SHOWN 172\nCAP 1 1280 800 60 57 7\n"));
        try { dimensions(Integer.MAX_VALUE,720); throw new AssertionError(); } catch (IOException expected) {}
        for (int n : new int[]{-2,0,MAX_FRAME+1}) {
            try { frameSize(n); throw new AssertionError(); } catch (IOException expected) {}
        }
        check(frameSize(-1)==-1 && frameSize(MAX_FRAME)==MAX_FRAME);
        for (int i=0;i<1000;i++) {
            InputQueue queue = new InputQueue();
            check(queue.offer("T D 0 0 0"));
            for (int n=0; n<100; n++) check(queue.offer("T M 0 0 "+n));
            check(queue.offer("T U 0 0 1"));
            check(queue.take().contains(" D ") && queue.take().endsWith("99") && queue.take().contains(" U "));
            queue.close();
            check(!queue.offer("late") && queue.take()==null);
        }
        InputQueue stalled = new InputQueue();
        for (int i=0;i<64;i++) check(stalled.offer("T D 0 0 0"));
        check(!stalled.offer("T U 0 0 0") && stalled.take()==null);
        System.out.println("PASS notices, frame bounds, shutdown, overload and 1000 input sessions");
    }
}
