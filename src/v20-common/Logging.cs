using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace TiaStMonitor.V20
{
    internal static class Log
    {
        static readonly object Gate = new object();
        static readonly Dictionary<string, int> FaultCounts = new Dictionary<string, int>();
        static string logPath;
        static long logBytes;
        const long MaxLogBytes = 512 * 1024;

        public static void Init(string dir, string fileName = "editor-v20.log")
        {
            lock (Gate)
            {
                Directory.CreateDirectory(dir);
                logPath = Path.Combine(dir, string.IsNullOrEmpty(fileName) ? "editor-v20.log" : fileName);
                logBytes = File.Exists(logPath) ? new FileInfo(logPath).Length : 0;
            }
        }

        public static void Write(string message)
        {
            lock (Gate)
            {
                try
                {
                    if (string.IsNullOrEmpty(logPath)) return;
                    if (logBytes > MaxLogBytes)
                    {
                        string old = logPath + ".1";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(logPath, old);
                        logBytes = 0;
                    }
                    string line = DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + " " + message + "\r\n";
                    File.AppendAllText(logPath, line, new UTF8Encoding(false));
                    logBytes += Encoding.UTF8.GetByteCount(line);
                }
                catch { }
            }
        }

        public static void Error(string area, Exception ex)
        {
            int count;
            lock (Gate)
            {
                if (!FaultCounts.TryGetValue(area, out count)) count = 0;
                count++;
                FaultCounts[area] = count;
            }
            if (count <= 2 || count % 100 == 0)
                Write("FAULT area=" + area + " count=" + count + " " + ex.GetType().Name + ": " + ex.Message);
        }
    }
}
