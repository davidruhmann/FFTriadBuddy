using System;
using System.IO;
using System.Reflection;

namespace MgAl2O4.Utils
{
    public class Logger
    {
        private static StreamWriter logWriter;
        private static StreamWriter logWriterDefault;

        private static bool isSuperVerbose = false;
        
        // 線程安全鎖對象
        private static readonly object logLock = new object();

        public static void Initialize(string[] Args)
        {
            // 獲取應用程序目錄（FFTriadBuddy 根目錄）
            string appRootPath = GetApplicationRootPath();
            string logDirectory = Path.Combine(appRootPath, "log");
            
            // 確保 log 目錄存在
            try
            {
                Directory.CreateDirectory(logDirectory);
            }
            catch (Exception) { }

            foreach (string cmdArg in Args)
            {
                if (cmdArg == "-log")
                {
                    string debugLogPath = Path.Combine(logDirectory, "debugLog.txt");
                    logWriter = new StreamWriter(debugLogPath, append: false); // 每次啟動清空 log
                    string separator = new string('=', 80);
                    logWriter.WriteLine(separator);
                    logWriter.WriteLine($"程序啟動時間: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                    logWriter.WriteLine(separator);
                    logWriter.Flush();
                }
                else if (cmdArg == "-verbose")
                {
                    isSuperVerbose = true;
                }
            }

            try
            {
                string outputLogPath = Path.Combine(logDirectory, "outputLog.txt");
                logWriterDefault = new StreamWriter(outputLogPath, append: false); // 每次啟動清空 log
                string separator = new string('=', 80);
                logWriterDefault.WriteLine(separator);
                logWriterDefault.WriteLine($"程序啟動時間: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                logWriterDefault.WriteLine(separator);
                logWriterDefault.Flush();
            }
            catch (Exception) { }
        }

        private static string GetApplicationRootPath()
        {
            try
            {
                // 獲取程序集位置
                string assemblyLocation = Assembly.GetEntryAssembly().Location;
                string assemblyDirectory = Path.GetDirectoryName(assemblyLocation);
                
                // 如果是開發環境（在 bin\Debug 或 bin\Release 中），向上找到項目根目錄
                string[] devIgnorePatterns = new string[] { @"\bin\Debug", @"\bin\Release" };
                foreach (string pattern in devIgnorePatterns)
                {
                    if (assemblyDirectory.EndsWith(pattern, StringComparison.OrdinalIgnoreCase))
                    {
                        // 移除 bin\Debug 或 bin\Release，然後再移除 sources（如果存在）
                        assemblyDirectory = assemblyDirectory.Remove(assemblyDirectory.Length - pattern.Length);
                        if (assemblyDirectory.EndsWith(@"\sources", StringComparison.OrdinalIgnoreCase))
                        {
                            assemblyDirectory = assemblyDirectory.Remove(assemblyDirectory.Length - @"\sources".Length);
                        }
                        break;
                    }
                }
                
                return assemblyDirectory;
            }
            catch (Exception)
            {
                // 如果獲取失敗，使用當前工作目錄
                return Environment.CurrentDirectory;
            }
        }

        public static void Close()
        {
            lock (logLock)
            {
                try
                {
                    if (logWriter != null)
                    {
                        logWriter.Flush();
                        logWriter.Close();
                        logWriter = null;
                    }
                    
                    if (logWriterDefault != null)
                    {
                        logWriterDefault.Flush();
                        logWriterDefault.Close();
                        logWriterDefault = null;
                    }
                }
                catch (Exception) { }
            }
        }

        public static bool IsActive()
        {
            return logWriter != null;
        }

        public static bool IsSuperVerbose()
        {
            return isSuperVerbose;
        }

        public static void WriteLine(string str)
        {
            if (isSuperVerbose)
            {
                str = DateTime.Now.ToString("hh:mm:ss.fff") + ": " + str;
            }

            Console.WriteLine(str);

            // 使用鎖來確保線程安全
            lock (logLock)
            {
                if (logWriter != null)
                {
                    try
                    {
                        logWriter.WriteLine(str);
                        logWriter.Flush();
                    }
                    catch (Exception) { } // 忽略寫入錯誤，避免影響程序運行
                }

                if (logWriterDefault != null)
                {
                    try
                    {
                        logWriterDefault.WriteLine(str);
                        logWriterDefault.Flush();
                    }
                    catch (Exception) { } // 忽略寫入錯誤，避免影響程序運行
                }
            }
        }

        public static void WriteLine(string fmt, params object[] args)
        {
            WriteLine(string.Format(fmt, args));
        }
    }
}
