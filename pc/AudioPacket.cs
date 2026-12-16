using System;
using System.Buffers.Binary;

// AUDIO 1 is offered separately from HELLO 1. Only clients that advertise
// both may receive -4, delay in ms, byte count and stereo S16LE at 48 kHz.
static class AudioPacket
{
    public const int Header = 12, Limit = 9600;
    public static bool CanSend(bool enabled, bool negotiated, string line) =>
        enabled && negotiated && line == "AUDIO 1";

    public static int Encode(Span<byte> packet,ReadOnlySpan<byte> pcm,int gain,int delay)
    {
        if (pcm.Length is < 4 or > Limit || pcm.Length%4 != 0 || gain is < 0 or > 100 || delay is < 0 or > 500)
            throw new ArgumentOutOfRangeException(nameof(pcm));
        BinaryPrimitives.WriteInt32BigEndian(packet,-4);
        BinaryPrimitives.WriteInt32BigEndian(packet[4..],delay);
        BinaryPrimitives.WriteInt32BigEndian(packet[8..],pcm.Length);
        var payload = packet[Header..];
        if (gain == 100) pcm.CopyTo(payload);
        else for (int i=0;i<pcm.Length;i+=2)
        {
            int sample = BinaryPrimitives.ReadInt16LittleEndian(pcm[i..]);
            BinaryPrimitives.WriteInt16LittleEndian(payload[i..],(short)(sample*gain/100));
        }
        return Header+pcm.Length;
    }
}
