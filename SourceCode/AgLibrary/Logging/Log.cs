using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace AgLibrary.Logging
{
    public static class Log
    {
        public static StringBuilder sbEvents = new StringBuilder();
        private static string logsDirectory = "";

        public static void EventWriter(string message)
        {
            // (background threads write too: one line at a time, never in the middle of a save)
            lock (sbEvents)
            {
                sbEvents.Append(DateTime.Now.ToString("T", CultureInfo.InvariantCulture));
                sbEvents.Append("-> ");
                sbEvents.Append(message);
                sbEvents.Append("\r");
            }
        }

        /// <summary>
        /// Logs an error with details for conversion failures
        /// </summary>
        public static void ErrorWriter(string source, string component, string result, Exception ex = null)
        {
            lock (sbEvents)
            {
                sbEvents.Append(DateTime.Now.ToString("T", CultureInfo.InvariantCulture));
                sbEvents.Append("-> ");
                sbEvents.Append($"Error in {source} - {component}: {result}");
                if (ex != null)
                {
                    sbEvents.Append(" | Exception: ");
                    sbEvents.Append(ex.Message);
                }
                sbEvents.Append("\r");
            }
        }

        public static void FileSaveSystemEvents()
        {
            if (logsDirectory != "")
            {
                // what is there now goes to the file; what comes meanwhile waits for the next save
                string text;
                lock (sbEvents)
                {
                    text = sbEvents.ToString();
                    sbEvents.Clear();
                }
                if (text.Length == 0) return;
                try
                {
                    using (StreamWriter writer = new StreamWriter(logsDirectory, true))
                    {
                        writer.Write(text);
                    }
                }
                catch
                {
                    // eg someone has onedrive client locking the file: kept for the next save (not without end)
                    lock (sbEvents)
                    {
                        if (sbEvents.Length + text.Length < 1000000) sbEvents.Insert(0, text);
                    }
                }
            }
        }

        /// <param name="maxLines">a day's work is some 250 lines: about two weeks, so what went wrong in the field can still
        /// be looked up at home</param>
        public static void CheckLogSize(string logFile, int maxLines = 3000)
        {
            logsDirectory = logFile;

            if (!File.Exists(logFile)) return;

            string[] lines = File.ReadAllLines(logFile);
            if (lines.Length > maxLines)
            {
                string[] trimmed = new string[maxLines];
                Array.Copy(lines, lines.Length - maxLines, trimmed, 0, maxLines);
                File.WriteAllLines(logFile, trimmed);
                sbEvents.Append("Log trimmed to last " + maxLines + " lines\r");
            }
        }
    }
}
