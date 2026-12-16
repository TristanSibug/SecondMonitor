using System;
using System.Drawing;
using System.IO;

// Collect uncorrected tablet positions in display-local pixels. Median error
// tolerates one stray tap. A translation cannot fix stretching or rotation.
sealed class Calibration(Size size)
{
    readonly int[] dx = new int[5], dy = new int[5];
    public int Count { get; private set; }
    public Point Target => Count switch {
        0 => new(size.Width/6, size.Height/6),
        1 => new(size.Width*5/6, size.Height/6),
        2 => new(size.Width*5/6, size.Height*5/6),
        3 => new(size.Width/6, size.Height*5/6),
        _ => new(size.Width/2, size.Height/2)
    };

    public bool Tap(Point raw)
    {
        if (Count >= dx.Length) return false;
        var target = Target;
        int x = target.X-raw.X, y = target.Y-raw.Y;
        if (Math.Abs(x) > Math.Min(200,size.Width/4) || Math.Abs(y) > Math.Min(200,size.Height/4)) return false;
        dx[Count] = x;
        dy[Count++] = y;
        return true;
    }

    public Point? Correction()
    {
        if (Count != dx.Length) return null;
        static int Median(int[] data) { var copy = (int[])data.Clone(); Array.Sort(copy); return copy[2]; }
        int x = Median(dx), y = Median(dy), matches = 0;
        int tolerance = Math.Max(10,Math.Min(size.Width,size.Height)/60);
        for (int i=0; i<Count; i++)
            if (Math.Abs(dx[i]-x) <= tolerance && Math.Abs(dy[i]-y) <= tolerance) matches++;
        return matches >= 4 ? new Point(x,y) : null;
    }
}

// Store calibration independently so recalibrating never changes a video
// preset or opts a tablet into automatic streaming.
sealed record TouchCorrection(int X,int Y)
{
    public static TouchCorrection Load(string path, AppSettings legacy)
    {
        try
        {
            if (File.Exists(path))
            {
                var parts = File.ReadAllLines(path);
                if (parts.Length == 2 && int.TryParse(parts[0],out int x) && int.TryParse(parts[1],out int y)
                    && x is >= -200 and <= 200 && y is >= -200 and <= 200) return new(x,y);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return new(legacy.OffsetX,legacy.OffsetY);
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp = path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllLines(temp,new[]{X.ToString(),Y.ToString()});
            File.Move(temp,path,true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
