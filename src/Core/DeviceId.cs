using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Ro2rwPc
{
    /// <summary>Which physical unit a dump came from: the eMMC CID (manufacturer, product name, serial) is unique per chip.</summary>
    public sealed class DeviceId
    {
        public string Cid, Maker, Product;
        public override string ToString() { return Maker + " " + Product + " (CID " + Cid + ")"; }
    }

    public static class DeviceIds
    {
        /// <summary>SP Flash Tool writes its detailed logs here, one folder per run; the eMMC CID is in them, not in the console output.</summary>
        public static string SpLogRoot { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SP_FT_Logs"); } }

        const string FileName = "device.txt";

        static readonly Dictionary<int, string> Makers = new Dictionary<int, string>
        { { 0x15, "Samsung" }, { 0x90, "SK hynix" }, { 0x13, "Micron" }, { 0xFE, "Micron" }, { 0x45, "SanDisk" }, { 0x11, "Kioxia" }, { 0x70, "Kingston" }, { 0xD6, "Foresee" }, { 0x9B, "YMTC" }, { 0x8F, "UNIC" } };

        /// <summary>Finds a CID in SP's log ("EMMC: cid[0x47000115 0x4d423645 ...]", little-endian words) or in mtkclient's ("EMMC CID: 1501...").</summary>
        public static DeviceId Parse(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            byte[] cid = null;
            var sp = Regex.Matches(text, @"EMMC: cid\[0x([0-9a-fA-F]{8}) 0x([0-9a-fA-F]{8}) 0x([0-9a-fA-F]{8}) 0x([0-9a-fA-F]{8})\]");
            if (sp.Count > 0)
            {
                var m = sp[sp.Count - 1];
                cid = new byte[16];
                for (int w = 0; w < 4; w++)
                    BitConverter.GetBytes(Convert.ToUInt32(m.Groups[w + 1].Value, 16)).CopyTo(cid, w * 4);   // little-endian words = CID bytes in order
            }
            else
            {
                var mt = Regex.Match(text, @"EMMC CID:\s*([0-9a-fA-F]{32})");
                if (mt.Success) cid = Enumerable.Range(0, 16).Select(i => Convert.ToByte(mt.Groups[1].Value.Substring(i * 2, 2), 16)).ToArray();
            }
            if (cid == null || cid.All(b => b == 0)) return null;
            string maker; if (!Makers.TryGetValue(cid[0], out maker)) maker = "0x" + cid[0].ToString("X2");
            string product = new string(cid.Skip(3).Take(6).Select(b => b >= 0x20 && b < 0x7F ? (char)b : '?').ToArray()).Trim();
            return new DeviceId { Cid = string.Concat(cid.Select(b => b.ToString("x2"))), Maker = maker, Product = product };
        }

        /// <summary>The CID from the newest SP log written since <paramref name="sinceUtc"/>, or null.</summary>
        public static DeviceId FromSpLogs(string logRoot, DateTime sinceUtc)
        {
            if (!Directory.Exists(logRoot)) return null;
            var files = new DirectoryInfo(logRoot).GetFiles("*.log", SearchOption.AllDirectories)
                .Where(f => f.LastWriteTimeUtc >= sinceUtc).OrderByDescending(f => f.LastWriteTimeUtc);
            foreach (var f in files)
            {
                string text;
                try { using (var s = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) using (var r = new StreamReader(s)) text = r.ReadToEnd(); }
                catch { continue; }
                var id = Parse(text);
                if (id != null) return id;
            }
            return null;
        }

        public static void Save(string projectRoot, DeviceId id)
        {
            if (id == null) return;
            File.WriteAllText(Path.Combine(projectRoot, FileName),
                "cid=" + id.Cid + "\r\nmaker=" + id.Maker + "\r\nproduct=" + id.Product + "\r\nseen_utc=" + DateTime.UtcNow.ToString("u") + "\r\n", new UTF8Encoding(false));
        }

        public static DeviceId Load(string projectRoot)
        {
            string p = Path.Combine(projectRoot ?? "", FileName);
            if (!File.Exists(p)) return null;
            var d = new DeviceId();
            foreach (var l in File.ReadAllLines(p))
            {
                int i = l.IndexOf('='); if (i < 0) continue;
                string k = l.Substring(0, i).Trim(), v = l.Substring(i + 1).Trim();
                if (k == "cid") d.Cid = v; else if (k == "maker") d.Maker = v; else if (k == "product") d.Product = v;
            }
            return string.IsNullOrEmpty(d.Cid) ? null : d;
        }

        static string ShortName(DeviceId id) { return (id.Maker + " " + id.Product).Trim(); }

        /// <summary>Maker, product and the CID tail, for the device strip: "Samsung GE6BMB · CID …a390ae35e7".</summary>
        public static string Summary(DeviceId id)
        {
            if (id == null) return "—";
            string tail = id.Cid != null && id.Cid.Length >= 10 ? id.Cid.Substring(id.Cid.Length - 10) : id.Cid;
            return ShortName(id) + " · CID …" + tail;
        }

        /// <summary>The persistent strip line: the connected unit vs the project's, with a warning when they differ.</summary>
        public static string StripLine(DeviceId project, DeviceId seen)
        {
            if (seen != null && project != null && !Same(project, seen))
                return "⚠ מחובר " + ShortName(seen) + " · הפרויקט " + ShortName(project);
            if (seen != null && project == null) return "מכשיר: " + ShortName(seen) + " (לא בפרויקט)";
            if (seen != null) return "מכשיר: " + ShortName(seen);
            if (project != null) return "פרויקט: " + ShortName(project) + " (לא מחובר)";
            return "אין מכשיר מזוהה";
        }

        public static bool Same(DeviceId a, DeviceId b) { return a != null && b != null && string.Equals(a.Cid, b.Cid, StringComparison.OrdinalIgnoreCase); }
    }
}
