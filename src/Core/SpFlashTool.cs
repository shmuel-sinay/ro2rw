using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Ro2rwPc
{
    /// <summary>
    /// Drives a user-installed SP Flash Tool in console mode (flash_tool.exe -r -i config.xml)
    /// to flash the edited partitions automatically. SP Flash Tool itself is NOT bundled
    /// (closed source) - the user points to their own flash_tool.exe.
    /// The generated config performs DOWNLOAD ONLY - never a format.
    /// </summary>
    public static class SpFlashTool
    {
        public sealed class Rom { public int Index; public string Name; public string File; }

        /// <summary>Parses an SP scatter to the list of partitions marked is_download=true that have a real file.</summary>
        public static List<Rom> EnabledRoms(string scatterPath, string filesDir)
        {
            var text = File.ReadAllText(scatterPath).Replace("\r\n", "\n");
            var blocks = Regex.Split(text, @"(?m)^-?\s*partition_index\s*:");
            var roms = new List<Rom>();
            for (int i = 1; i < blocks.Length; i++)
            {
                var b = "partition_index:" + blocks[i];
                int idx = ParseIndex(Field(b, "partition_index"));
                string name = Field(b, "partition_name");
                string file = Field(b, "file_name");
                bool dl = (Field(b, "is_download") ?? "").Trim().ToLowerInvariant() == "true";
                if (!dl || string.IsNullOrEmpty(file) || file.ToUpperInvariant() == "NONE") continue;
                if (Flasher.IsDangerous(name)) continue;   // device-unique: never flashed, whatever the scatter says
                string full = Path.IsPathRooted(file) ? file : Path.Combine(filesDir, Path.GetFileName(file));
                if (!File.Exists(full)) continue;
                roms.Add(new Rom { Index = idx, Name = name, File = full });
            }
            return roms;
        }

        static string Field(string block, string key)
        {
            var m = Regex.Match(block, @"(?m)^\s*" + Regex.Escape(key) + @"\s*:\s*(.+?)\s*$");
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }

        static int ParseIndex(string s)
        {
            if (s == null) return -1;
            var m = Regex.Match(s, @"(\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value) : -1;
        }

        public static string FindDa(string flashToolExe)
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(flashToolExe));
            foreach (var n in new[] { "MTK_AllInOne_DA.bin", "DA_PL.bin", "MTK_AllInOne_DA_5.2308.bin" })
            {
                var p = Path.Combine(dir, n);
                if (File.Exists(p)) return p;
            }
            var any = Directory.GetFiles(dir, "MTK_AllInOne_DA*.bin").OrderBy(x => x).FirstOrDefault();
            return any;
        }

        /// <summary>Writes a console-mode config.xml (download-only) and returns its path.</summary>
        public static string BuildConfig(string outDir, string scatterPath, string daPath, string platform, bool ufs, List<Rom> roms, string comPort)
        {
            if (roms.Count == 0) throw new InvalidOperationException("אין מחיצות מסומנות לצריבה ב-scatter");
            if (string.IsNullOrEmpty(daPath) || !File.Exists(daPath))
                throw new FileNotFoundException("לא נמצא קובץ DA (MTK_AllInOne_DA.bin). בחר אותו מתיקיית SP Flash Tool.");
            var sb = new StringBuilder();
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
            sb.AppendLine("<flashtool-config version=\"2.0\">");
            sb.AppendLine("  <general>");
            sb.AppendLine("    <chip-name>" + (string.IsNullOrEmpty(platform) ? "MT6765" : platform) + "</chip-name>");
            sb.AppendLine("    <storage-type>" + (ufs ? "UFS" : "EMMC") + "</storage-type>");
            sb.AppendLine("    <download-agent>" + Esc(daPath) + "</download-agent>");
            sb.AppendLine("    <scatter>" + Esc(scatterPath) + "</scatter>");
            sb.AppendLine("    <rom-list>");
            foreach (var r in roms)
                sb.AppendLine("      <rom index=\"" + r.Index + "\" enable=\"true\">" + Esc(r.File) + "</rom>");
            sb.AppendLine("    </rom-list>");
            sb.AppendLine("    " + Connection(comPort));
            sb.AppendLine("  </general>");
            sb.AppendLine("  <commands>");
            sb.AppendLine("    <!-- DOWNLOAD ONLY - no format, so nothing is erased -->");
            sb.AppendLine("    <da-download-all>");
            sb.AppendLine("    </da-download-all>");
            sb.AppendLine("  </commands>");
            sb.AppendLine("</flashtool-config>");
            string path = Path.Combine(outDir, "sp_flash_config.xml");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            return path;
        }

        internal static string Esc(string s) { return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;"); }

        // console_mode.xsd requires <connection>; same attributes as the rb_without_scatter.xml sample shipped with SP
        internal static string Connection(string comPort)
        {
            if (!string.IsNullOrEmpty(comPort))
                return "<connection type=\"BromUART\" port=\"" + Esc(comPort) + "\" timeout-count=\"3600000\" />";
            return "<connection type=\"BromUSB\" high-speed=\"true\" power=\"AutoDetect\" timeout-count=\"3600000\" com-port=\"\" />";
        }

        /// <summary>Partitions worth reading back for editing; used when the project has no scatter to take names from.</summary>
        public static readonly string[] DefaultReadbackPartitions =
        {
            "boot", "init_boot", "vendor_boot", "recovery", "dtbo", "vbmeta", "vbmeta_system", "vbmeta_vendor", "lk", "logo", "super"
        };

        /// <summary>Partition names from an SP scatter (all of them, not only is_download), minus preloader and optionally userdata.</summary>
        public static List<string> ScatterPartitions(string scatterPath, bool skipUserdata)
        {
            var text = File.ReadAllText(scatterPath).Replace("\r\n", "\n");
            var names = new List<string>();
            foreach (Match m in Regex.Matches(text, @"(?m)^\s*partition_name\s*:\s*(\S+)"))
            {
                string n = m.Groups[1].Value;
                string low = n.ToLowerInvariant();
                if (low == "preloader" || low == "pgpt" || low == "sgpt" || low == "none") continue;
                if (skipUserdata && low == "userdata") continue;
                if (!names.Contains(n)) names.Add(n);
            }
            return names;
        }

        /// <summary>Output file for a partition: &lt;name&gt;.img in outDir.</summary>
        public static string ReadbackFile(string outDir, string partition) { return Path.Combine(outDir, partition + ".img"); }

        /// <summary>Writes a readback-withoutscatter config (partition names resolved by SP from the device) and returns its path.</summary>
        public static string BuildReadbackConfig(string cfgDir, string outDir, string daPath, string platform, bool ufs, IList<string> partitions, string comPort)
        {
            if (partitions == null || partitions.Count == 0) throw new InvalidOperationException("לא נבחרו מחיצות לשאיבה");
            if (string.IsNullOrEmpty(platform) || !Regex.IsMatch(platform, @"^MT[0-9]{4}[A-Z]?$"))
                throw new InvalidOperationException("לא זוהה מעבד (למשל MT6765). הזן אותו ידנית.");
            if (string.IsNullOrEmpty(daPath) || !File.Exists(daPath))
                throw new FileNotFoundException("לא נמצא קובץ DA (MTK_AllInOne_DA.bin). בחר אותו מתיקיית SP Flash Tool.");
            var sb = new StringBuilder();
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\" ?>");
            sb.AppendLine("<flashtool-config version=\"2.0\">");
            sb.AppendLine("  <general>");
            sb.AppendLine("    <chip-name>" + platform + "</chip-name>");
            sb.AppendLine("    <storage-type>" + (ufs ? "UFS" : "EMMC") + "</storage-type>");
            sb.AppendLine("    <download-agent>" + Esc(daPath) + "</download-agent>");
            sb.AppendLine("    <scatter></scatter>");
            sb.AppendLine("    <rom-list></rom-list>");
            sb.AppendLine("    " + Connection(comPort));
            sb.AppendLine("  </general>");
            sb.AppendLine("  <commands>");
            sb.AppendLine("    <!-- READ ONLY - nothing is written to the device -->");
            sb.AppendLine("    <readback-withoutscatter>");
            sb.AppendLine("      <readback-list>");
            foreach (var p in partitions)
                sb.AppendLine("        <readback-rom-item readback-partion=\"" + Esc(p) + "\">" + Esc(ReadbackFile(outDir, p)) + "</readback-rom-item>");
            sb.AppendLine("      </readback-list>");
            sb.AppendLine("    </readback-withoutscatter>");
            sb.AppendLine("  </commands>");
            sb.AppendLine("</flashtool-config>");
            string path = Path.Combine(cfgDir, "sp_readback_config.xml");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            return path;
        }

        /// <summary>SP fails the BROM handshake (STATUS_BROM_CMD_STARTCMD_FAIL) when the cable goes in at the wrong moment; the cure is to unplug and plug again,
        /// so run it again (up to <paramref name="attempts"/> times) while that is the only problem. Output of every attempt is appended to <paramref name="cap"/>.</summary>
        public static int RunExeRetry(MtkClient runner, string exe, string args, string workDir, StringBuilder cap, string label, int attempts = 10, int waitMs = 4000)
        {
            int rc = 0;
            for (int i = 1; i <= attempts; i++)
            {
                var one = new StringBuilder();
                rc = runner.RunExe(exe, args, workDir, one, label);
                lock (cap) cap.Append(one.ToString());
                if (rc == 0 || one.ToString().IndexOf("STARTCMD_FAIL", StringComparison.OrdinalIgnoreCase) < 0 || i == attempts) return rc;
                runner.Log("לחיצת היד עם המכשיר נכשלה (ניסיון " + i + " מתוך " + attempts + "). נתק את הכבל, המתן שנייה וחבר שוב (אפשר להחזיק כפתור וולום).");
                for (int k = 0; k < waitMs / 100; k++) { if (runner.Cancelled()) throw new OperationCanceledException(); System.Threading.Thread.Sleep(100); }
            }
            return rc;
        }

        /// <summary>Runs flash_tool.exe on a readback config. Success = every requested file exists and is non-empty (the log text is not trusted).
        /// Returns the partitions that were read.</summary>
        public static List<string> RunReadback(string flashToolExe, string configPath, string outDir, IList<string> partitions, string comPort, MtkClient runner)
        {
            Directory.CreateDirectory(outDir);
            var cap = new StringBuilder();
            int rc = RunExeRetry(runner, flashToolExe, ConsoleArgs(configPath, comPort, false), Path.GetDirectoryName(flashToolExe), cap, "flash_tool");
            try { File.WriteAllText(Path.Combine(Path.GetDirectoryName(configPath), "sp_readback_log.txt"), cap.ToString(), new UTF8Encoding(true)); } catch { }
            var done = new List<string>();
            foreach (var p in partitions)
            {
                var fi = new FileInfo(ReadbackFile(outDir, p));
                if (fi.Exists && fi.Length > 0) done.Add(p);
            }
            if (done.Count == 0)
                throw new IOException("SP Flash Tool לא שאבה אף מחיצה (קוד " + rc + "). " + (Hint(cap.ToString()) ?? "ראה sp_readback_log.txt"));
            return done;
        }

        /// <summary>Checks whether flash_tool.exe exposes a console/batch mode (-i / -b / console).</summary>
        public static bool SupportsConsole(string flashToolExe, MtkClient runner)
        {
            try
            {
                var cap = new StringBuilder();
                runner.RunExe(flashToolExe, "--help", Path.GetDirectoryName(flashToolExe), cap, "flash_tool");
                string h = cap.ToString().ToLowerInvariant();
                return h.Contains("-i") || h.Contains("console") || h.Contains("-b") || h.Contains("scatter");
            }
            catch { return false; }
        }

        /// <summary>Console arguments. -r sends SP's log to us (without it nothing can be checked); -b only reboots the device afterwards.</summary>
        public static string ConsoleArgs(string configPath, string comPort, bool reboot)
        {
            return "-r" + (reboot ? " -b" : "") + " -i \"" + configPath + "\"" + (string.IsNullOrEmpty(comPort) ? "" : " -p " + comPort);
        }

        /// <summary>A plain-language next step for the SP errors met on real devices, or null.</summary>
        /// <summary>Live state for the green progress bar, updated from SP's download log line by line.</summary>
        public sealed class FlashProgress { public string Partition = ""; public int Percent, Index, Total; public bool Done; }

        static readonly Regex ReWriting = new Regex(@"writing to (\S+)|WRITE TO PARTITION \[ (\S+) \]", RegexOptions.IgnoreCase);
        static readonly Regex RePercent = new Regex(@"Download Flash (\d+)|(\d+)% of (?:image )?data");

        /// <summary>Reads one SP log line into <paramref name="p"/>: a new partition bumps Index and resets the percent, a flash/sent line sets it, and a success line marks Done. Returns true when the line changed something.</summary>
        public static bool AdvanceProgress(string line, FlashProgress p)
        {
            if (line == null) return false;
            var w = ReWriting.Match(line);
            if (w.Success)
            {
                p.Partition = w.Groups[1].Success ? w.Groups[1].Value : w.Groups[2].Value;
                p.Percent = 0; p.Index++;
                return true;
            }
            var pc = RePercent.Match(line);
            if (pc.Success)
            {
                p.Percent = int.Parse(pc.Groups[1].Success ? pc.Groups[1].Value : pc.Groups[2].Value);
                return true;
            }
            if (line.IndexOf("Download Succeeded", StringComparison.OrdinalIgnoreCase) >= 0 || line.IndexOf("S_DONE", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                p.Percent = 100; p.Done = true;
                return true;
            }
            return false;
        }

        public static string Hint(string log)
        {
            log = log ?? "";
            if (log.Contains("STATUS_PRELOADER_INVALID"))
                return "המכשיר התחבר במצב BROM (עם לחצני עוצמה), ובמצב הזה SP צריך preloader ונכשל. נתק, כבה את המכשיר וחבר אותו בלי ללחוץ על כפתורים.";
            if (log.Contains("STATUS_SEC_IMG_TYPE_MISMATCH"))
                return "SP דחה קובץ שאינו תמונה תקינה למחיצה הזו (בדרך כלל קובץ אפסים משאיבה של slot ריק, או מחיצה גולמית). אל תצרוב שאיבה גולמית שלמה - רק את הקבצים הערוכים.";
            if (log.Contains("STATUS_READ_DATA_EXCEPTION"))
                return "החיבור נותק באמצע הקריאה. חבר ישירות ליציאה במחשב (לא דרך מפצל), עם כבל קצר, ונסה שוב.";
            if (log.Contains("STARTCMD_FAIL"))
                return "לחיצת היד עם המכשיר נכשלה: נתק את הכבל, חכה שתי שניות וחבר שוב כשהמכשיר כבוי.";
            return null;
        }

        /// <summary>Reads a download log: which partitions SP started writing, and how it ended.</summary>
        public static SpFlashResult ParseFlashResult(string log)
        {
            var r = new SpFlashResult();
            log = log ?? "";
            foreach (Match m in Regex.Matches(log, @"writing to (\S+)"))
                if (!r.Written.Contains(m.Groups[1].Value)) r.Written.Add(m.Groups[1].Value);
            r.Ok = log.Contains("Download Succeeded") || log.Contains("S_DONE");
            if (!r.Ok)
            {
                var errs = Regex.Matches(log, @"STATUS_[A-Z0-9_]+");
                if (errs.Count > 0) r.Error = errs[errs.Count - 1].Value;
            }
            r.NothingWritten = !r.Ok && r.Written.Count == 0 && r.Error == null;
            return r;
        }

        /// <summary>Runs a download config (-r -b -i config.xml) and throws unless the log shows SP finished; the message says what was already written.</summary>
        public static void Run(string flashToolExe, string configPath, string comPort, MtkClient runner)
        {
            var cap = new StringBuilder();
            int rc = RunExeRetry(runner, flashToolExe, ConsoleArgs(configPath, comPort, true), Path.GetDirectoryName(flashToolExe), cap, "flash_tool");
            string text = cap.ToString();
            try { File.WriteAllText(Path.Combine(Path.GetDirectoryName(configPath), "sp_flash_log.txt"), text, new UTF8Encoding(true)); } catch { }
            // the exit code is not reliable (1 after good runs, and SP exits quietly when it never wrote anything), so judge by the log
            var r = ParseFlashResult(text);
            if (r.Ok) return;
            if (r.NothingWritten)
                throw new IOException("SP לא כתב כלום למכשיר (קוד " + rc + "). בדרך כלל זה קורה כשהמכשיר מתחבר במצב BROM (עם לחצני עוצמה): במצב הזה SP צריך preloader ויוצא בלי לעשות כלום. נתק, כבה את המכשיר וחבר אותו בלי ללחוץ על כפתורים.");
            if (r.Written.Count > 0)
                throw new IOException("SP נעצר עם " + (r.Error ?? "שגיאה") + " אחרי שהתחיל לכתוב: " + string.Join(", ", r.Written) + ". המכשיר צרוב חלקית - אל תדליק אותו; צרוב שוב או שחזר מהגיבוי. " + (Hint(text) ?? "ראה sp_flash_log.txt."));
            throw new IOException("SP Flash Tool נכשלה" + (r.Error != null ? ": " + r.Error : "") + " (קוד " + rc + "). שום מחיצה לא נכתבה. " + (Hint(text) ?? "ראה sp_flash_log.txt."));
        }
    }
}

namespace Ro2rwPc
{
    /// <summary>What a flash_tool download run did, read from its redirected log.</summary>
    public sealed class SpFlashResult
    {
        public bool Ok;
        public bool NothingWritten;
        public string Error;
        public System.Collections.Generic.List<string> Written = new System.Collections.Generic.List<string>();
    }
}
