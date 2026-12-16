using System;
using System.IO;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;

// WASAPI shared loopback mirrors playback. It never opens the microphone or
// changes the PC's default output or volume.
sealed class DesktopAudio : IDisposable
{
    sealed class Loopback(MMDevice device) : WasapiCapture(device,false,40)
    {
        protected override AudioClientStreamFlags GetAudioClientStreamFlags() =>
            base.GetAudioClientStreamFlags() | AudioClientStreamFlags.Loopback;
    }

    readonly CancellationTokenSource closed = new();
    readonly Thread worker;
    readonly byte[] packet = new byte[AudioPacket.Header + AudioPacket.Limit];
    readonly Stream stream;
    readonly object writeLock;
    readonly AppSettings settings;
    readonly Action<string> log;

    public DesktopAudio(Stream stream, object writeLock, AppSettings settings, Action<string> log)
    {
        this.stream = stream;
        this.writeLock = writeLock;
        this.settings = settings;
        this.log = log;
        worker = new Thread(Capture) { IsBackground = true, Name = "PC audio" };
        worker.Start();
    }

    void Capture()
    {
        bool warned = false;
        while (!closed.IsCancellationRequested)
        {
            try
            {
                using var devices = new MMDeviceEnumerator();
                using var device = devices.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
                using var capture = new Loopback(device) { WaveFormat = new WaveFormat(48000,16,2) };
                capture.DataAvailable += Send;
                capture.StartRecording();
                log("PC audio enabled on the tablet.");
                warned = false;
                while (!closed.Token.WaitHandle.WaitOne(3000))
                {
                    if (capture.CaptureState == CaptureState.Stopped)
                        throw new InvalidOperationException("Audio capture stopped.");
                    using var current = devices.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
                    if (current.ID != device.ID) break;
                }
            }
            catch (Exception ex)
            {
                if (closed.IsCancellationRequested) break;
                if (!warned) log("Audio unavailable. Check the default Windows playback device. Retrying. "+ex.Message);
                warned = true;
                closed.Token.WaitHandle.WaitOne(3000);
            }
        }
    }

    void Send(object sender,WaveInEventArgs e)
    {
        // Never accumulate audio behind a blocked video write.
        for (int pos=0; pos<e.BytesRecorded && !closed.IsCancellationRequested; pos+=AudioPacket.Limit)
        {
            int bytes = Math.Min(e.BytesRecorded-pos,AudioPacket.Limit);
            int size = AudioPacket.Encode(packet,e.Buffer.AsSpan(pos,bytes),settings.AudioVolume,settings.AudioDelay);
            if (!Monitor.TryEnter(writeLock,5)) return;
            try
            {
                if (!closed.IsCancellationRequested) stream.Write(packet,0,size);
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException)
            {
                closed.Cancel();
                // A partial record cannot be recovered on this socket.
                stream.Close();
            }
            finally { Monitor.Exit(writeLock); }
        }
    }

    public void Dispose()
    {
        closed.Cancel();
        if (worker.Join(1000)) closed.Dispose();
    }
}
