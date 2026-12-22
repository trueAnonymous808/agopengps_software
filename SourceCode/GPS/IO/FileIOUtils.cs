using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using AgOpenGPS.Core.Models;

namespace AgOpenGPS.IO
{
    public static class FileIoUtils
    {
        // ---- Formatting helper ----
        public static string FormatDouble(double value, int decimals)
        {
            return Math.Round(value, decimals).ToString(CultureInfo.InvariantCulture);
        }

        // ---- Parsing helpers ----

        public static int ParseIntSafe(string line)
        {
            int v;
            if (!string.IsNullOrWhiteSpace(line) &&
                int.TryParse(line.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
            {
                return v;
            }
            return 0;
        }

        /// <summary>
        /// Reads count points. nextCount: the block was cut short by a power cut and the next one's count line came
        /// instead of a point; the caller goes on with it, so only the broken block is lost and not the one after it.
        /// </summary>
        public static List<vec3> ReadVec3Block(StreamReader r, int count, out string nextCount)
        {
            nextCount = null;
            var list = new List<vec3>(count > 0 ? count : 0);
            for (int i = 0; i < count && !r.EndOfStream; i++)
            {
                string line = r.ReadLine() ?? string.Empty;
                var words = line.Split(',');
                if (words.Length == 1 && int.TryParse(line.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                {
                    nextCount = line;
                    break;
                }
                if (words.Length < 3) continue;

                double e, n, h;
                if (double.TryParse(words[0], NumberStyles.Float, CultureInfo.InvariantCulture, out e) &&
                    double.TryParse(words[1], NumberStyles.Float, CultureInfo.InvariantCulture, out n) &&
                    double.TryParse(words[2], NumberStyles.Float, CultureInfo.InvariantCulture, out h))
                {
                    list.Add(new vec3(e, n, h));
                }
            }
            return list;
        }

        /// <summary>
        /// Opens a file that grows by the minute (worked area, contour, elevation) to add to its end. Written through to
        /// the disk: a tractor is often switched off by the key. After a save cut short by that, the first line starts
        /// on a line of its own.
        /// </summary>
        public static StreamWriter OpenAppend(string path)
        {
            var fs = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read, 65536, FileOptions.WriteThrough);
            try
            {
                bool brokenLine = false;
                if (fs.Length > 0)
                {
                    fs.Seek(-1, SeekOrigin.End);
                    brokenLine = fs.ReadByte() != '\n';
                }
                fs.Seek(0, SeekOrigin.End);
                var writer = new StreamWriter(fs, new System.Text.UTF8Encoding(false));
                if (brokenLine) writer.WriteLine();
                return writer;
            }
            catch
            {
                fs.Dispose();
                throw;
            }
        }
    }

    /// <summary>
    /// A StreamWriter for files that are rewritten completely (boundary, tracks, flags...). It writes to a
    /// temporary file next to the target and swaps it in when disposed, so a power cut or crash in the middle of
    /// a save leaves the previous file intact instead of a truncated one.
    /// </summary>
    public sealed class AtomicStreamWriter : StreamWriter
    {
        private readonly string target;
        private readonly string temp;
        private bool swapped;

        // written through to the disk (not left in the write cache): a tractor is often switched off by the key
        // seconds after a save, and the swap below must never put a file in place whose data is not yet on disk
        private AtomicStreamWriter(string target, string temp)
            : base(new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough),
                   new System.Text.UTF8Encoding(false))
        {
            this.target = target;
            this.temp = temp;
        }

        public static AtomicStreamWriter Create(string target)
        {
            return new AtomicStreamWriter(target, target + ".tmp");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !swapped)
            {
                Flush();
                if (BaseStream is FileStream fs) fs.Flush(true);
            }
            base.Dispose(disposing);
            if (!disposing || swapped) return;
            swapped = true;

            try
            {
                if (File.Exists(target)) File.Replace(temp, target, null);
                else File.Move(temp, target);
            }
            catch (IOException)
            {
                // e.g. a virus scanner holding the file: fall back to a plain overwrite
                File.Copy(temp, target, true);
                File.Delete(temp);
            }
        }
    }
}
