using Droute.Core.Discord;
using Droute.Core.Installation;
using System;

namespace Droute.Installer.Classes
{
    internal enum MessageLevel
    {
        Info,
        Stage,
        Success,
        Warning,
        Error
    }

    internal static class PatchActions
    {
        public static bool Install(DiscordBranch branch, Action<MessageLevel, string> log, Action<int> progress = null,
            DiscordInstallation installation = null)
            => Execute(branch, true, log, progress, installation);

        public static bool Uninstall(DiscordBranch branch, Action<MessageLevel, string> log, Action<int> progress = null,
            DiscordInstallation installation = null, string rootDirectory = null)
            => Execute(branch, false, log, progress, installation, rootDirectory);

        public static bool InstallPortable(string appDirectory, Action<MessageLevel, string> log, Action<int> progress = null)
            => ExecutePortable(appDirectory, true, log, progress);

        public static bool UninstallPortable(string appDirectory, Action<MessageLevel, string> log, Action<int> progress = null)
            => ExecutePortable(appDirectory, false, log, progress);

        private static bool ExecutePortable(string appDirectory, bool install,
            Action<MessageLevel, string> log, Action<int> progress)
        {
            try
            {
                log(MessageLevel.Info, install
                    ? $"Installing portable Droute to {appDirectory}."
                    : $"Removing portable Droute from {appDirectory}.");
                progress?.Invoke(0);

                Action<int, string> onProgress = (percent, message) =>
                {
                    log(MessageLevel.Stage, message);
                    progress?.Invoke(percent);
                };

                if (install)
                {
                    var files = InstallationFiles.FromBytes(Properties.Resources.Droute64, Properties.Resources.WeaveProxy,
                        Properties.Resources.SquirrelHook, Properties.Resources.SquirrelConfig);
                    Action<string> onWarning = warning => log(MessageLevel.Warning, warning);
                    PatchInstaller.InstallPortable(appDirectory, files, onProgress, onWarning);
                }
                else
                {
                    PatchInstaller.UninstallPatch(appDirectory);
                }

                progress?.Invoke(100);
                log(MessageLevel.Success, install
                    ? $"Portable Droute installed to {appDirectory}."
                    : $"Portable Droute removed from {appDirectory}.");
                return true;
            }
            catch (Exception ex)
            {
                log(MessageLevel.Error, ex.Message);
                return false;
            }
        }

        private static bool Execute(DiscordBranch branch, bool install,
            Action<MessageLevel, string> log, Action<int> progress, DiscordInstallation installation, string rootDirectory = null)
        {
            try
            {
                string target = rootDirectory ?? installation?.RootDirectory ?? branch.ToString();
                log(MessageLevel.Info, install
                    ? $"Installing Droute for Discord {target}."
                    : $"Removing Droute from Discord {target}.");
                progress?.Invoke(0);

                Action<int, string> onProgress = (percent, message) =>
                {
                    log(MessageLevel.Stage, message);
                    progress?.Invoke(percent);
                };

                if (install)
                {
                    var files = InstallationFiles.FromBytes(Properties.Resources.Droute64, Properties.Resources.WeaveProxy,
                        Properties.Resources.SquirrelHook, Properties.Resources.SquirrelConfig);

                    Action<string> onWarning = warning => log(MessageLevel.Warning, warning);
                    if (installation == null)
                        PatchInstaller.Install(branch, files, onProgress, onWarning);
                    else
                        PatchInstaller.Install(installation, files, onProgress, onWarning);
                }
                else if (rootDirectory != null)
                {
                    PatchInstaller.UninstallFromRoot(rootDirectory, onProgress);
                }
                else if (installation == null)
                {
                    PatchInstaller.Uninstall(branch, onProgress);
                }
                else
                {
                    PatchInstaller.Uninstall(installation, onProgress);
                }

                progress?.Invoke(100);
                log(MessageLevel.Success, install
                    ? $"Droute installed for Discord {target}."
                    : $"Droute removed from Discord {target}.");
                return true;
            }
            catch (Exception ex)
            {
                log(MessageLevel.Error, ex.Message);
                return false;
            }
        }
    }
}
