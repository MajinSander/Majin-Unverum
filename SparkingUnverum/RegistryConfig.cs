using Microsoft.Win32;
using System;

namespace SparkingUnverum
{
    public static class RegistryConfig
    {
        // GameBanana 1-click install buttons open unverum: links, the scheme is shared with the classic Unverum
        // so whichever manager registered it last receives the links
        // .majin files (lists of mods shared by friends) open with Majin Unverum
        public static bool InstallListHandler()
        {
            var appPath = Environment.ProcessPath;
            try
            {
                using (var extension = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ModListShare.Extension))
                    extension.SetValue("", ListType);
                using var type = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ListType);
                type.SetValue("", Loc.T("Share.FileType"));
                using (var icon = type.CreateSubKey("DefaultIcon"))
                    icon.SetValue("", $"\"{appPath}\",0");
                using var command = type.CreateSubKey(@"shell\open\command");
                command.SetValue("", $"\"{appPath}\" {App.ImportArgument} \"%1\"");
                return true;
            }
            catch
            {
                return false;
            }
        }
        public const string ListType = "MajinUnverum.List";

        // nxm:// links of the "Mod Manager Download" buttons of nexusmods.com. Vortex and Mod Organizer use them too:
        // the command that was there is kept so it can be given back
        private const string NxmKey = @"Software\Classes\nxm";
        public static string NxmCommand()
        {
            try
            {
                using var command = Registry.CurrentUser.OpenSubKey(NxmKey + @"\shell\open\command");
                return command?.GetValue("") as string;
            }
            catch
            {
                return null;
            }
        }
        public static string OwnNxmCommand => $"\"{Environment.ProcessPath}\" -download \"%1\"";
        public static bool NxmIsOurs() => NxmCommand() is { } command && command.Contains(System.IO.Path.GetFileName(Environment.ProcessPath), StringComparison.OrdinalIgnoreCase)
            && command.Contains("-download", StringComparison.OrdinalIgnoreCase);

        public static bool InstallNxmHandler()
        {
            var appPath = Environment.ProcessPath;
            try
            {
                using var reg = Registry.CurrentUser.CreateSubKey(NxmKey);
                reg.SetValue("", "URL:nxm");
                reg.SetValue("URL Protocol", "");
                using (var icon = reg.CreateSubKey("DefaultIcon"))
                    icon.SetValue("", $"\"{appPath}\",0");
                using var command = reg.CreateSubKey(@"shell\open\command");
                command.SetValue("", OwnNxmCommand);
                return true;
            }
            catch
            {
                return false;
            }
        }

        // Gives nxm:// back to the program that had it (Vortex, Mod Organizer), or removes it if nobody had it
        public static bool RestoreNxmHandler(string previous)
        {
            try
            {
                if (string.IsNullOrEmpty(previous))
                {
                    if (NxmIsOurs())
                        Registry.CurrentUser.DeleteSubKeyTree(NxmKey, false);
                    return true;
                }
                using var command = Registry.CurrentUser.CreateSubKey(NxmKey + @"\shell\open\command");
                command.SetValue("", previous);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool InstallGBHandler()
        {
            var appPath = Environment.ProcessPath;
            try
            {
                using var reg = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Unverum");
                reg.SetValue("", "URL:unverum");
                reg.SetValue("URL Protocol", "");
                using (var icon = reg.CreateSubKey("DefaultIcon"))
                    icon.SetValue("", $"\"{appPath}\",0");
                using var command = reg.CreateSubKey(@"shell\open\command");
                command.SetValue("", $"\"{appPath}\" -download \"%1\"");
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
