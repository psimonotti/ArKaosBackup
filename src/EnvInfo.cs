using System;
using System.IO;

namespace ArKaosBackup
{
    /// <summary>
    /// Folders of the Windows user being worked on. Normally those of the current user;
    /// in "sandbox" mode (tests only) they are fake folders under a test directory and the
    /// registry goes to HKCU\Software\ArKaosBackupSandbox\...
    /// </summary>
    public class EnvInfo
    {
        public string MachineName;
        public string UserName;
        public string UserProfile;
        public string Documents;
        public string Roaming;
        public string Local;
        public string Desktop;
        /// <summary>ArKaos registry key, relative to HKEY_CURRENT_USER.</summary>
        public string RegistryKey;
        public bool IsSandbox;

        public string ArKaosDocuments { get { return Path.Combine(Documents, "ArKaos"); } }

        public static EnvInfo Current()
        {
            var e = new EnvInfo();
            e.MachineName = Environment.MachineName;
            e.UserName = Environment.UserName;
            e.UserProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            e.Documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            e.Roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            e.Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            e.Desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            e.RegistryKey = @"Software\ArKaos";
            return e;
        }

        /// <summary>Fake environment for tests: no real file or registry key is touched.</summary>
        public static EnvInfo Sandbox(string dir, string userName)
        {
            var e = new EnvInfo();
            string root = Path.GetFullPath(dir);
            e.MachineName = "SANDBOX";
            e.UserName = userName;
            e.UserProfile = Path.Combine(root, "Users", userName);
            e.Documents = Path.Combine(e.UserProfile, "Documents");
            e.Roaming = Path.Combine(e.UserProfile, @"AppData\Roaming");
            e.Local = Path.Combine(e.UserProfile, @"AppData\Local");
            e.Desktop = Path.Combine(e.UserProfile, "Desktop");
            e.RegistryKey = @"Software\ArKaosBackupSandbox\" + userName + @"\ArKaos";
            e.IsSandbox = true;
            return e;
        }
    }
}
