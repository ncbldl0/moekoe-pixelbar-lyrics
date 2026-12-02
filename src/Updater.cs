// Updater.cs — 插件自更新
// 思路：宿主 exe 自己没法被替换（Windows 不允许删除正在运行的映像），
// 所以宿主把新包写到临时目录，复制一份自己当"更新器"拉起来，然后自己退出；
// 更新器等到宿主真没了，才把插件目录改名、解包、重开 MoeKoe。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;

namespace PixelBarHost
{
    internal static class Updater
    {
        internal static string WorkDir
        {
            get
            {
                string d = Path.Combine(Path.GetTempPath(), "moekoe-pixelbar-update");
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }

        // HTTP 口收到的二进制包：先落盘、先校验，校验不过一律不动旧版本
        internal static string InstallRaw(byte[] data, out int code)
        {
            code = 200;
            if (data == null || data.Length < 100)
            {
                code = 400;
                return "{\"ok\":false,\"error\":\"没收到内容\"}";
            }
            string zip = Path.Combine(WorkDir, "incoming.zip");
            try
            {
                try { if (File.Exists(zip)) File.Delete(zip); } catch { }
                File.WriteAllBytes(zip, data);
            }
            catch (Exception ex)
            {
                code = 500;
                return "{\"ok\":false,\"error\":" + Json.Esc("写临时文件失败：" + ex.Message) + "}";
            }
            return InstallFile(zip, out code);
        }

        internal static string InstallFile(string zip, out int code)
        {
            code = 200;
            string pluginDir = PluginDir();
            string bad = ValidateZip(zip);
            if (bad != null)
            {
                code = 400;
                return "{\"ok\":false,\"error\":" + Json.Esc(bad) + "}";
            }

            string moekoe = FindMoeKoe();
            string updater = Path.Combine(WorkDir, "updater.exe");
            try { File.Copy(System.Reflection.Assembly.GetExecutingAssembly().Location, updater, true); }
            catch (Exception ex)
            {
                code = 500;
                return "{\"ok\":false,\"error\":" + Json.Esc("更新器复制失败：" + ex.Message) + "}";
            }

            string log = Path.Combine(WorkDir, "update.log");
            WLog(log, "");
            WLog(log, "==== 收到更新请求：包 " + new FileInfo(zip).Length + " 字节，插件目录 " + pluginDir +
                      "，MoeKoe " + (moekoe == null ? "未找到" : moekoe));
            string argsStr = "--apply-update \"" + pluginDir + "\" \"" + zip + "\" " +
                Process.GetCurrentProcess().Id + " \"" + (moekoe == null ? "" : moekoe) + "\" \"" + log + "\"";
            try
            {
                var psi = new ProcessStartInfo(updater, argsStr);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WorkingDirectory = WorkDir;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                code = 500;
                return "{\"ok\":false,\"error\":" + Json.Esc("更新器起不来：" + ex.Message) + "}";
            }

            // 先把话回给页面，再体面退出（退出后 exe 才解锁，更新器才动得手）
            var t = new Thread(delegate()
            {
                Thread.Sleep(1200);
                try { Console.Out.Flush(); } catch { }
                Environment.Exit(0);
            });
            t.IsBackground = true;
            t.Start();

            return "{\"ok\":true,\"size\":" + new FileInfo(zip).Length + ",\"pluginDir\":" + Json.Esc(pluginDir) +
                   ",\"moekoe\":" + Json.Esc(moekoe == null ? "" : moekoe) + "}";
        }

        static string ValidateZip(string zip)
        {
            try
            {
                using (var z = ZipFile.OpenRead(zip))
                {
                    bool manifest = false, exe = false;
                    foreach (var e in z.Entries)
                    {
                        string n = e.FullName.Replace('\\', '/');
                        if (n == "manifest.json" || n.EndsWith("/manifest.json", StringComparison.OrdinalIgnoreCase)) manifest = true;
                        if (n == "bin/win32/PixelBarHost.exe" || n.EndsWith("/bin/win32/PixelBarHost.exe", StringComparison.OrdinalIgnoreCase)) exe = true;
                    }
                    if (!manifest) return "这个 zip 里没有 manifest.json，不是 MoeKoe 插件包";
                    if (!exe) return "这个 zip 里没有 bin/win32/PixelBarHost.exe，装上去也不会有声音";
                }
            }
            catch (Exception ex) { return "zip 打不开：" + ex.Message; }
            return null;
        }

        internal static string PluginDir()
        {
            string exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
            string d = Path.GetDirectoryName(exe);
            d = Path.GetDirectoryName(d);   // bin
            d = Path.GetDirectoryName(d);   // 插件根目录
            return d;
        }

        // 只认 MoeKoe 主程序。别的插件也带着名字里带 moekoe 的本地程序
        // （比如 MoeKoeMusic-OfflineDownloader 的 moekoe-saver.exe），不能当成主程序去重启。
        static string FindMoeKoe()
        {
            string fallback = null;
            try
            {
                foreach (var pr in Process.GetProcesses())
                {
                    string n = null, f = null;
                    try { n = pr.ProcessName; } catch { continue; }
                    if (n.IndexOf("moekoe", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    try { f = pr.MainModule.FileName; } catch { continue; }
                    if (string.IsNullOrEmpty(f) || !f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(f)) continue;
                    if (f.IndexOf("\\extensions\\", StringComparison.OrdinalIgnoreCase) >= 0) continue;   // 插件自带的本地程序
                    if (n.Equals("MoeKoe Music", StringComparison.OrdinalIgnoreCase)) return f;
                    if (fallback == null && f.IndexOf("moekoe", StringComparison.OrdinalIgnoreCase) >= 0) fallback = f;
                }
            }
            catch { }
            return fallback;
        }

        static bool Alive(int pid)
        {
            try { var pr = Process.GetProcessById(pid); return !pr.HasExited; }
            catch { return false; }
        }

        internal static void WLog(string log, string msg)
        {
            try { File.AppendAllText(log, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + "\r\n", new UTF8Encoding(false)); }
            catch { }
        }

        // ============ 子进程模式：等宿主退出 → 备份旧目录 → 放新版本 → 重开 MoeKoe ============
        internal static int RunApply(string[] a)
        {
            string pluginDir = a.Length > 1 ? a[1] : null;
            string zip = a.Length > 2 ? a[2] : null;
            int pid = 0;
            if (a.Length > 3) int.TryParse(a[3], out pid);
            string moekoe = a.Length > 4 ? a[4] : "";
            string log = a.Length > 5 ? a[5] : Path.Combine(WorkDir, "update.log");

            if (string.IsNullOrEmpty(pluginDir) || string.IsNullOrEmpty(zip) || !File.Exists(zip))
            {
                WLog(log, "参数不完整，更新放弃");
                return 2;
            }

            WLog(log, "更新器启动，等宿主 pid=" + pid + " 退出");
            for (int i = 0; i < 120 && pid > 0; i++)
            {
                if (!Alive(pid)) break;
                Thread.Sleep(250);
            }
            Thread.Sleep(600);
            WLog(log, "宿主已退出，开始替换");

            string stage = Path.Combine(WorkDir, "stage");
            try { if (Directory.Exists(stage)) Directory.Delete(stage, true); } catch { }
            try
            {
                Directory.CreateDirectory(stage);
                ZipFile.ExtractToDirectory(zip, stage);
            }
            catch (Exception ex)
            {
                WLog(log, "解压失败：" + ex.Message);
                return 3;
            }

            string src = stage;
            try
            {
                string[] dirs = Directory.GetDirectories(stage);
                string[] files = Directory.GetFiles(stage);
                if (dirs.Length == 1 && files.Length == 0) src = dirs[0];
            }
            catch { }
            if (!File.Exists(Path.Combine(src, "manifest.json")))
            {
                WLog(log, "解压出来的东西里没有 manifest.json，更新放弃");
                return 4;
            }

            KillMoeKoe(log);
            Thread.Sleep(1500);

            string backup = pluginDir + ".old-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            bool renamed = false;
            for (int i = 0; i < 40; i++)
            {
                try
                {
                    if (Directory.Exists(pluginDir)) Directory.Move(pluginDir, backup);
                    renamed = true;
                    break;
                }
                catch (Exception ex)
                {
                    WLog(log, "旧目录改名失败(" + i + ")：" + ex.Message);
                    Thread.Sleep(400);
                }
            }
            if (!renamed)
            {
                WLog(log, "旧目录挪不动，说明还有进程占着 bin\\win32\\PixelBarHost.exe，更新放弃（旧版本没动）");
                return 5;
            }

            try
            {
                Directory.Move(src, pluginDir);
                WLog(log, "新版本已就位：" + pluginDir);
            }
            catch (Exception ex)
            {
                WLog(log, "新版本落地失败：" + ex.Message + "，回滚旧版本");
                try { if (Directory.Exists(pluginDir)) Directory.Delete(pluginDir, true); } catch { }
                try { Directory.Move(backup, pluginDir); WLog(log, "回滚完成"); }
                catch (Exception e2) { WLog(log, "回滚失败：" + e2.Message); }
                return 6;
            }

            if (!string.IsNullOrEmpty(moekoe) && File.Exists(moekoe))
            {
                try
                {
                    var psi = new ProcessStartInfo(moekoe);
                    psi.UseShellExecute = true;
                    psi.WorkingDirectory = Path.GetDirectoryName(moekoe);
                    Process.Start(psi);
                    WLog(log, "已重新打开 MoeKoe：" + moekoe);
                }
                catch (Exception ex) { WLog(log, "重开 MoeKoe 失败：" + ex.Message); }
            }
            else WLog(log, "不知道 MoeKoe 装在哪，请手动打开");

            try { Directory.Delete(backup, true); WLog(log, "旧版本备份已清掉"); }
            catch (Exception ex) { WLog(log, "旧版本备份留着（下次再清）：" + ex.Message); }
            return 0;
        }

        // 只关主程序，外加我们自己的宿主；别的插件的本地程序不管（MoeKoe 一关，它们自己会因为管道断掉而退出）
        static void KillMoeKoe(string log)
        {
            int n = 0;
            try
            {
                foreach (var pr in Process.GetProcesses())
                {
                    try
                    {
                        string name = pr.ProcessName;
                        bool main = name.Equals("MoeKoe Music", StringComparison.OrdinalIgnoreCase) ||
                                    name.StartsWith("MoeKoe Music ", StringComparison.OrdinalIgnoreCase);
                        bool mine = name.Equals("PixelBarHost", StringComparison.OrdinalIgnoreCase);
                        if (!main && !mine) continue;
                        pr.Kill();
                        n++;
                    }
                    catch { }
                }
            }
            catch { }
            WLog(log, "已关闭进程 " + n + " 个");
        }
    }
}
