using Droute.Core.Discord;
using Droute.Core.Installation;
using System;

namespace Droute.Installer.Classes
{
    internal enum MessageLevel
    {
        Info,
        Stage,
        Ok,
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
            string stage = "Preparing installation";
            Action<string> onLog = message => log(MessageLevel.Info, message);
            try
            {
                log(MessageLevel.Info, install
                    ? $"Installing Droute for Discord {branch}..."
                    : $"Removing Droute from Discord {branch}...");
                if (install && installation == null)
                    installation = Discord.GetInstallation(branch);

                if (install)
                    log(MessageLevel.Info, $"Target: {installation.AppDirectory}");
                progress?.Invoke(0);

                Action<int, string> onProgress = (percent, message) =>
                {
                    stage = message;
                    log(MessageLevel.Stage, message);
                    progress?.Invoke(percent);
                };
                Action<string> onInfo = message =>
                {
                    stage = message;
                    log(MessageLevel.Info, message);
                };
                Action<string> onOk = message => log(MessageLevel.Ok, message);

                if (install)
                {
                    var files = InstallationFiles.FromBytes(Properties.Resources.Droute64, Properties.Resources.WeaveProxy,
                        Properties.Resources.SquirrelHook, Properties.Resources.SquirrelConfig);

                    Action<string> onWarning = warning =>
                    {
                        log(MessageLevel.Warning, warning);
                    };
                    PatchInstaller.Install(installation, files, onProgress, onWarning, onLog, onOk, onInfo);
                }
                else if (rootDirectory != null)
                {
                    PatchInstaller.UninstallFromRoot(rootDirectory, onProgress, onLog, onInfo, onOk);
                }
                else if (installation == null)
                {
                    PatchInstaller.Uninstall(branch, onProgress, onLog, onInfo, onOk);
                }
                else
                {
                    PatchInstaller.Uninstall(installation, onProgress, onLog, onInfo, onOk);
                }

                progress?.Invoke(100);
                log(MessageLevel.Success, install ? "Installation completed!" : "Removal completed!");
                return true;
            }
            catch (Exception ex)
            {
                log(MessageLevel.Error, $"Failed during {stage.TrimEnd('.')}: {ex.Message}");
                return false;
            }
        }
    }
}
