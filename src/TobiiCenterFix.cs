using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using Microsoft.Win32;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

internal static class TobiiCenterFix
{
    internal const string ServiceName = "TobiiIS5LEYETRACKER5";
    internal const string Exe = "platform_runtime_IS5LEYETRACKER5_service.exe";
    private const string Title = "Tobii ET5 Center Fix";
    private const string StagePrefix = "Tobii-ET5-CenterFix-";
    private const string StockHash = "0F13B1F1CFA4CA9BB6F02580E7C3780EB455057AB210FCAC186AC61FE82DC469";
    private const string FixedHash = "1EA0AB9FD1C56E111CC6D23EAB75063F8DF4D67BCE8C86498CD03A884F0ECB35";
    private static readonly string[] Libraries = {
        "inference_engine.dll", "libmmd.dll", "mkl_tiny_tbb.dll", "MKLDNNPlugin.dll",
        "msvcp140.dll", "svml_dispmd.dll", "tbb.dll", "tbbmalloc.dll",
        "vcomp140.dll", "vcruntime140_1.dll", "vcruntime140.dll"
    };
    private static readonly SecurityIdentifier Admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier SystemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
    private static readonly string ProgramFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    private static readonly string FileRepository = Path.Combine(Environment.SystemDirectory, @"DriverStore\FileRepository");

    internal static bool Same(string a, string b) { return String.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    private static string Hash(byte[] data)
    {
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
    }
    private static string FileHash(string path)
    {
        using (var file = File.OpenRead(path))
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
    }
    internal static byte[] FixedImage(string source)
    {
        byte[] image = File.ReadAllBytes(source);
        if (Hash(image) != StockHash)
            throw new InvalidOperationException("This launcher supports Tobii ET5 driver 1.133.0.30004 only. The installed runtime does not match that build.");
        // Only the 19 enabled AU flags in the embedded Head Tracker.cfg.
        int[] flags = {4683288,4683292,4683296,4683300,4683304,4683308,4683312,4683316,4683320,4683324,
                       4683329,4683334,4683339,4683364,4683369,4683374,4683379,4683384,4683389};
        foreach (int offset in flags) {
            if (image[offset] != (byte)'1') throw new InvalidDataException("Unexpected expression flag.");
            image[offset] = (byte)'0';
        }
        if (Hash(image) != FixedHash) throw new InvalidDataException("The result differs from the tested fix.");
        return image;
    }

    internal static string StockPath(string configured)
    {
        string directory = Path.GetDirectoryName(configured);
        string leaf = Path.GetFileName(directory);
        if (!Same(Path.GetFileName(configured), Exe) || String.IsNullOrEmpty(leaf))
            throw new InvalidOperationException("Unexpected Tobii service executable: " + configured);
        if (Same(Path.GetDirectoryName(directory), ProgramFiles) && leaf.StartsWith(StagePrefix, StringComparison.OrdinalIgnoreCase))
            leaf = leaf.Substring(StagePrefix.Length);
        else if (!Same(Path.GetDirectoryName(directory), FileRepository))
            throw new InvalidOperationException("Unexpected Tobii service folder: " + directory);
        if (!Regex.IsMatch(leaf, @"\Aeyetracker5\.inf_amd64_[0-9a-f]{16}\z", RegexOptions.IgnoreCase))
            throw new InvalidOperationException("Unrecognized ET5 Driver Store folder: " + leaf);
        string stock = Path.Combine(FileRepository, leaf, Exe);
        if (!File.Exists(stock)) throw new FileNotFoundException("The installed Tobii runtime could not be located.", stock);
        return stock;
    }
    internal static string StagePath(string stock)
    {
        return Path.Combine(ProgramFiles, StagePrefix + Path.GetFileName(Path.GetDirectoryName(stock)), Exe);
    }

    private static void CheckPrivate(FileSystemInfo item, FileSystemSecurity acl)
    {
        if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Unexpected link in runtime staging: " + item.FullName);
        IdentityReference owner = acl.GetOwner(typeof(SecurityIdentifier));
        if (!owner.Equals(Admins) && !owner.Equals(SystemSid))
            throw new IOException("Unexpected owner: " + item.FullName);
        foreach (FileSystemAccessRule rule in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            if (rule.AccessControlType == AccessControlType.Allow &&
                !rule.IdentityReference.Equals(Admins) && !rule.IdentityReference.Equals(SystemSid))
                throw new IOException("Unexpected access permissions: " + item.FullName);
    }
    private static void VerifyStage(string dir, string sourceDir)
    {
        var folder = new DirectoryInfo(dir);
        CheckPrivate(folder, folder.GetAccessControl());
        var expected = new HashSet<string>(Libraries, StringComparer.OrdinalIgnoreCase) { Exe };
        foreach (FileSystemInfo item in folder.GetFileSystemInfos()) {
            var file = item as FileInfo;
            if (file == null || !expected.Remove(file.Name))
                throw new IOException("Unexpected item in runtime staging: " + item.Name);
            CheckPrivate(file, file.GetAccessControl());
            string wanted = Same(file.Name, Exe) ? FixedHash : FileHash(Path.Combine(sourceDir, file.Name));
            if (FileHash(file.FullName) != wanted) throw new IOException("Staged runtime file differs: " + file.Name);
        }
        if (expected.Count != 0) throw new IOException("Missing staged runtime file: " + expected.First());
    }
    internal static void Prepare(string stock, string stage)
    {
        byte[] fixedImage = FixedImage(stock);
        string dest = Path.GetDirectoryName(stage), sourceDir = Path.GetDirectoryName(stock);
        if (Directory.Exists(dest)) { VerifyStage(dest, sourceDir); return; }
        string temp = dest + "-" + Guid.NewGuid().ToString("N");
        var acl = new DirectorySecurity();
        acl.SetOwner(Admins);
        acl.SetAccessRuleProtection(true, false);
        foreach (var sid in new[] {Admins, SystemSid})
            acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        if (Directory.Exists(temp)) throw new IOException("Staging directory already exists.");
        Directory.CreateDirectory(temp, acl);
        try {
            File.WriteAllBytes(Path.Combine(temp, Exe), fixedImage);
            foreach (string name in Libraries) {
                using (var input = File.OpenRead(Path.Combine(sourceDir, name)))
                using (var output = new FileStream(Path.Combine(temp, name), FileMode.CreateNew, FileAccess.Write))
                    input.CopyTo(output);
            }
            foreach (string name in Libraries.Concat(new[]{Exe})) {
                // A local policy can default the owner of new files to the individual admin.
                var info = new FileInfo(Path.Combine(temp, name));
                var owner = info.GetAccessControl(AccessControlSections.Owner);
                if (!owner.GetOwner(typeof(SecurityIdentifier)).Equals(Admins)) {
                    var fileOwner = new FileSecurity();
                    fileOwner.SetOwner(Admins);
                    info.SetAccessControl(fileOwner);
                }
            }
            VerifyStage(temp, sourceDir);
            Directory.Move(temp, dest);
        } finally {
            if (Directory.Exists(temp)) {
                foreach (string file in Libraries.Concat(new[]{Exe})) File.Delete(Path.Combine(temp, file));
                Directory.Delete(temp);
            }
        }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        bool check = args.Length == 1 && Same(args[0], "/check");
        try {
            bool restore = args.Length == 1 && Same(args[0], "/restore");
            if (args.Length > 0 && !restore && !check) throw new ArgumentException("Supported options are /check and /restore.");
            var svc = new RuntimeService();
            if (check) {
                FixedImage(StockPath(svc.Configured()));
                Console.WriteLine("Compatible. The generated runtime matches the tested fixed-expression build.");
                return 0;
            }
            if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)) {
                string launcher = typeof(TobiiCenterFix).Assembly.Location;
                using (var elevated = Process.Start(new ProcessStartInfo(launcher, restore ? "/restore" : "") {
                    UseShellExecute = true, Verb = "runas", WorkingDirectory = Environment.SystemDirectory
                })) {
                    if (!restore) return 0;
                    elevated.WaitForExit();
                    return elevated.ExitCode;
                }
            }
            if (restore) {
                SetEnabled(svc, false);
                MessageBox.Show("Stock Tobii tracking is running.", Title, MessageBoxButton.OK, MessageBoxImage.Information);
            } else {
                var app = new Application();
                return app.Run(new CenterFixWindow(() => ReadStatus(svc), enabled => SetEnabled(svc, enabled)));
            }
            return 0;
        } catch (Exception e) {
            var win32 = e as Win32Exception;
            if (win32 != null && win32.NativeErrorCode == 1223) return 1;
            if (check) Console.Error.WriteLine(e.Message);
            else MessageBox.Show(e.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
    }

    internal static FixStatus ReadStatus(RuntimeService svc)
    {
        string stock = StockPath(svc.Configured());
        string running = svc.Running();
        if (running == null) return FixStatus.Stopped;
        if (Same(running, StagePath(stock))) return FixStatus.Active;
        return Same(running, stock) ? FixStatus.Stock : FixStatus.Other;
    }

    internal static void SetEnabled(RuntimeService svc, bool enabled)
    {
        using (var mutex = new Mutex(false, @"Global\TobiiET5CenterFix-3146B711")) {
            bool acquired;
            try { acquired = mutex.WaitOne(TimeSpan.FromSeconds(75)); } catch (AbandonedMutexException) { acquired = true; }
            if (!acquired) throw new IOException("Another launcher is still changing the Tobii service. Try again shortly.");
            try {
                string configured = svc.Configured(), stock = StockPath(configured), stage = StagePath(stock);
                if (enabled && Same(configured, stock) && Same(svc.Running(), stage)) return;
                if (enabled) Prepare(stock, stage);
                SwitchRuntime(svc, stock, stage, !enabled);
            } finally { mutex.ReleaseMutex(); }
        }
    }

    internal static void SwitchRuntime(RuntimeService svc, string stock, string stage, bool restore)
    {
        string target = restore ? stock : stage;
        string originalSetting = svc.Configured();
        if (!Same(originalSetting, stock) && !Same(originalSetting, stage))
            throw new InvalidOperationException("The installed Tobii configuration changed. Run the launcher again.");
        string running = svc.Running();
        if (Same(running, target)) { if (!Same(originalSetting, stock)) svc.SetPath(stock); return; }
        try {
            svc.Stop();
            if (!Same(svc.Configured(), originalSetting)) throw new IOException("The service configuration changed during launch.");
            if (!Same(originalSetting, target)) svc.SetPath(target);
            svc.Start();
            if (!Same(svc.Running(), target)) throw new IOException("The requested Tobii runtime did not start.");
            string settingAfterStart = svc.Configured();
            if (!Same(settingAfterStart, target)) throw new IOException("The service configuration changed during startup.");
            if (!Same(settingAfterStart, stock)) svc.SetPath(stock);
            if (!Same(svc.Running(), target)) throw new IOException("Tobii restarted during activation.");
        } catch (Exception failure) {
            try {
                string current = svc.Configured();
                if (!Same(current, stage) && !Same(current, stock))
                    throw new IOException("The Tobii service configuration was changed externally.");
                if (!Same(current, stock)) svc.SetPath(stock);
                if (!Same(svc.Running(), stock)) {
                    svc.Stop();
                    if (running != null) {
                        svc.Start();
                        if (!Same(svc.Running(), stock)) throw new IOException("Stock startup could not be verified.");
                    }
                }
            } catch (Exception recovery) {
                throw new IOException(failure.Message + "\n\nStock recovery failed: " + recovery.Message +
                    "\nRun TobiiCenterFix.exe /restore to retry recovery.", failure);
            }
            throw new IOException(failure.Message + "\n\nThe stock Tobii service configuration has been restored.", failure);
        }
    }
}

internal class RuntimeService
{
    private const string Service = TobiiCenterFix.ServiceName;
    public virtual string Configured()
    {
        string key = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\" + Service;
        string value = Registry.GetValue(key, "ImagePath", null) as string;
        if (String.IsNullOrEmpty(value)) throw new InvalidOperationException("Tobii Eye Tracker 5 runtime service was not found.");
        return Environment.ExpandEnvironmentVariables(value).Trim().Trim('"');
    }
    public virtual string Running()
    {
        using (var service = new ManagementObject("Win32_Service.Name='" + Service + "'")) {
            service.Get();
            if ((string)service["State"] == "Stopped") return null;
            int pid = Convert.ToInt32(service["ProcessId"]);
            if (pid == 0) throw new IOException("The Tobii service is changing state. Try again when it settles.");
            using (var process = Process.GetProcessById(pid)) return process.MainModule.FileName;
        }
    }
    public virtual void SetPath(string path)
    {
        using (var service = new ManagementObject("Win32_Service.Name='" + Service + "'"))
        using (var change = service.GetMethodParameters("Change")) {
            change["PathName"] = "\"" + path + "\"";
            using (var result = service.InvokeMethod("Change", change, null))
                if (Convert.ToUInt32(result["ReturnValue"]) != 0 || !TobiiCenterFix.Same(Configured(), path))
                    throw new IOException("Windows could not set the Tobii service path (code " + result["ReturnValue"] + ").");
        }
    }
    public virtual void Stop()
    {
        using (var svc = new ServiceController(Service)) {
            if (svc.Status == ServiceControllerStatus.Stopped) return;
            if (svc.Status != ServiceControllerStatus.StopPending) svc.Stop();
            svc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
        }
    }
    public virtual void Start()
    {
        using (var svc = new ServiceController(Service)) {
            if (svc.Status == ServiceControllerStatus.Stopped) svc.Start();
            svc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
        }
    }
}
