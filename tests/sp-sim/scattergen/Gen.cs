using System;
using System.IO;
using Ro2rwPc;

// Writes a correct SP scatter (pgpt + sgpt included, device-unique and all-zero images left as NONE)
// from a device GPT, using the program's own ScatterWriter. Only firmware partitions get is_download: true.
//   scattergen <gpt.bin> <imagesDir> <chip e.g. MT6765> [ufs]
static class Gen
{
    static bool AllZero(string path)
    {
        if (!File.Exists(path)) return true;
        var buf = new byte[1 << 20];
        using (var s = File.OpenRead(path)) { int n; while ((n = s.Read(buf, 0, buf.Length)) > 0) for (int i = 0; i < n; i++) if (buf[i] != 0) return false; }
        return true;
    }
    static int Main(string[] a)
    {
        if (a.Length < 3) { Console.WriteLine("usage: scattergen <gpt.bin> <imagesDir> <chip> [ufs]"); return 2; }
        var gpt = Gpt.Parse(File.ReadAllBytes(a[0]));
        string dir = Path.GetFullPath(a[1]), chip = a[2].ToUpperInvariant();
        bool ufs = a.Length > 3 && a[3].Equals("ufs", StringComparison.OrdinalIgnoreCase);
        Func<string, string> fileFor = name =>
        {
            if (Flasher.IsDangerous(name) || name.Equals("userdata", StringComparison.OrdinalIgnoreCase)) return null;
            string img = Path.Combine(dir, name + ".img");
            return File.Exists(img) && !AllZero(img) ? name + ".img" : null;
        };
        string path = ScatterWriter.Write(dir, "m393", gpt, chip, ufs, fileFor);
        int dl = 0; foreach (var e in SpDump.ReadScatter(path)) if (e.Download) dl++;
        Console.WriteLine("scatter: " + path);
        Console.WriteLine("download (checked): " + dl + " partitions");
        return 0;
    }
}
