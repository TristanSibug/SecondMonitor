using System;
using System.IO;

// AVI is used only on the local ffmpeg pipe: each 00dc chunk has a complete
// H.264 access unit and its length. The tablet still receives raw H.264 frames.
// Unlike scanning for the next AUD, this can deliver the last frame immediately.
sealed class AviFrameReader
{
    const uint MaxChunk = 32 * 1024 * 1024;
    readonly Stream stream;
    readonly byte[] header = new byte[8];
    readonly byte[] discard = new byte[8192];
    bool inMovie;
    public AviFrameReader(Stream stream)
    {
        this.stream = stream;
        stream.ReadExactly(header);
        if (!header.AsSpan(0,4).SequenceEqual("RIFF"u8)) throw new InvalidDataException("Expected ffmpeg AVI output.");
        byte[] type = new byte[4];
        stream.ReadExactly(type);
        if (!type.AsSpan().SequenceEqual("AVI "u8)) throw new InvalidDataException("Expected an AVI video stream.");
    }

    static uint Size(byte[] bytes)
    {
        return (uint)bytes[4] | (uint)bytes[5] << 8 | (uint)bytes[6] << 16 | (uint)bytes[7] << 24;
    }
    void Skip(uint count)
    {
        if (count > MaxChunk) throw new InvalidDataException("Oversized AVI metadata chunk.");
        while (count > 0)
        {
            int n = (int)Math.Min((uint)discard.Length, count);
            stream.ReadExactly(discard, 0, n); count -= (uint)n;
        }
    }
    public byte[] ReadFrame()
    {
        byte[] frame = null;
        return ReadInto(ref frame, 0) == 0 ? null : frame;
    }
    public int ReadInto(ref byte[] buffer, int offset)
    {
        while (true)
        {
            int first = stream.ReadByte();
            if (first < 0) return 0;
            header[0] = (byte)first;
            stream.ReadExactly(header, 1, 7);
            var tag = header.AsSpan(0,4);
            uint size = Size(header);
            if (tag.SequenceEqual("RIFF"u8) || tag.SequenceEqual("LIST"u8))
            {
                var kind = header.AsSpan(0,4);
                bool riff = tag.SequenceEqual("RIFF"u8);
                stream.ReadExactly(kind);
                if (riff)
                {
                    if (!kind.SequenceEqual("AVIX"u8)) throw new InvalidDataException("Unexpected AVI segment.");
                    inMovie = false;
                }
                else if (kind.SequenceEqual("movi"u8)) inMovie = true;
                else if (!kind.SequenceEqual("rec "u8))
                {
                    if (size < 4 || size > MaxChunk) throw new InvalidDataException("Invalid AVI list.");
                    Skip(size - 4 + (size & 1));
                }
                continue;
            }
            if (size > MaxChunk) throw new InvalidDataException("Oversized AVI frame.");
            if (inMovie && tag.SequenceEqual("00dc"u8) && size > 0)
            {
                if (size > 20 * 1024 * 1024) throw new InvalidDataException("Frame exceeds tablet capacity.");
                if (buffer == null || buffer.Length < offset + (int)size) buffer = new byte[offset + (int)size];
                stream.ReadExactly(buffer, offset, (int)size);
                if ((size & 1) != 0) Skip(1);
                return (int)size;
            }
            Skip(size + (size & 1));
        }
    }
}
