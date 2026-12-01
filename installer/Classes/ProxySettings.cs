using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace Droute.Installer.Classes
{
    internal class ProxySettings
    {
        public enum LogLevelValue
        {
            Trace = 0,
            Debug = 1,
            Info = 2,
            Warn = 3,
            Error = 4,
            Off = 5
        }

        private const string RegistryPath = @"Software\droute";
        private const string IniSection = "droute";
        private readonly string _iniPath;

        #region [ settings ]

        public string Host { get; set; } = "127.0.0.1";
        public int Port { get; set; } = 1080;

        public string User { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;

        public int ConnectTimeout { get; set; } = 5000;
        public int ReconnectInterval { get; set; } = 3000;
        public LogLevelValue LogLevel { get; set; } = LogLevelValue.Info;

        #endregion

        public bool UsesIni => !string.IsNullOrEmpty(_iniPath);
        public string IniPath => _iniPath;

        public ProxySettings(bool load = true)
            : this(null, load)
        {
        }

        public ProxySettings(string iniPath, bool load = true)
        {
            _iniPath = string.IsNullOrWhiteSpace(iniPath) ? null : iniPath;
            if (load)
                Load();
        }

        public void Load()
        {
            if (UsesIni)
            {
                LoadFromIni();
                return;
            }

            using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(RegistryPath))
            {
                if (rk == null)
                    return;

                foreach (var prop in GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (!prop.CanWrite)
                        continue;

                    object value = rk.GetValue(prop.Name);
                    if (value == null)
                        continue;

                    ApplyLoadedValue(prop, value);
                }
            }
        }

        public void Save()
        {
            Validate();

            if (UsesIni)
            {
                SaveToIni();
                return;
            }

            using (RegistryKey rk = Registry.CurrentUser.CreateSubKey(RegistryPath))
            {
                foreach (var prop in GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (!prop.CanWrite)
                        continue;

                    object value = prop.GetValue(this);
                    if (prop.PropertyType == typeof(int) || prop.PropertyType.IsEnum)
                        rk.SetValue(prop.Name, (int)value, RegistryValueKind.DWord);
                    else
                        rk.SetValue(prop.Name, value?.ToString() ?? string.Empty, RegistryValueKind.String);
                }
            }
        }

        public void Reset()
        {
            if (UsesIni)
            {
                if (File.Exists(_iniPath))
                    File.Delete(_iniPath);
            }
            else
            {
                Registry.CurrentUser.DeleteSubKeyTree(RegistryPath, throwOnMissingSubKey: false);
            }

            var defaults = new ProxySettings(null, false);
            foreach (var prop in GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (prop.CanWrite)
                    prop.SetValue(this, prop.GetValue(defaults));
            }
        }

        private void ApplyLoadedValue(PropertyInfo prop, object value)
        {
            try
            {
                if (prop.PropertyType.IsEnum)
                {
                    object enumValue = Enum.ToObject(prop.PropertyType, value);
                    if (!Enum.IsDefined(prop.PropertyType, enumValue))
                        throw new ArgumentException("Unknown value.");

                    prop.SetValue(this, enumValue);
                }
                else if (prop.PropertyType == typeof(int))
                    prop.SetValue(this, Convert.ToInt32(value));
                else
                    prop.SetValue(this, value.ToString());
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Unable to read setting {prop.Name}.", ex);
            }
        }

        private void LoadFromIni()
        {
            if (!File.Exists(_iniPath))
                return;

            var entries = ReadIniSection(_iniPath, IniSection);
            foreach (var prop in GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!prop.CanWrite || !entries.TryGetValue(prop.Name, out string raw))
                    continue;

                if (prop.PropertyType == typeof(int) || prop.PropertyType.IsEnum)
                {
                    if (int.TryParse(raw, out int num))
                        ApplyLoadedValue(prop, num);
                }
                else
                {
                    prop.SetValue(this, raw);
                }
            }
        }

        private void SaveToIni()
        {
            string dir = Path.GetDirectoryName(_iniPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var sb = new StringBuilder();
            sb.Append('[').Append(IniSection).Append("]\r\n");
            foreach (var prop in GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!prop.CanWrite)
                    continue;

                object value = prop.GetValue(this);
                string formatted = (prop.PropertyType == typeof(int) || prop.PropertyType.IsEnum)
                    ? ((int)value).ToString()
                    : (value?.ToString() ?? string.Empty);
                sb.Append(prop.Name).Append('=').Append(formatted).Append("\r\n");
            }

            File.WriteAllText(_iniPath, sb.ToString(), new UTF8Encoding(false));
        }

        private static Dictionary<string, string> ReadIniSection(string path, string sectionName)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            bool inSection = false;
            foreach (string rawLine in File.ReadAllLines(path))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line[0] == ';' || line[0] == '#')
                    continue;

                if (line[0] == '[' && line[line.Length - 1] == ']')
                {
                    inSection = string.Equals(line.Substring(1, line.Length - 2).Trim(), sectionName, StringComparison.OrdinalIgnoreCase);
                    continue;
                }

                if (!inSection)
                    continue;

                int eq = line.IndexOf('=');
                if (eq <= 0)
                    continue;

                string key = line.Substring(0, eq).Trim();
                string val = line.Substring(eq + 1).Trim();
                result[key] = val;
            }
            return result;
        }

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(Host))
                throw new ArgumentException("Proxy host must not be empty.");

            Host = Host.Trim();

            if (Port < 1 || Port > 65535)
                throw new ArgumentOutOfRangeException(nameof(Port), "Proxy port must be between 1 and 65535.");

            if (ConnectTimeout < 100)
                throw new ArgumentOutOfRangeException(nameof(ConnectTimeout), "Connection timeout must be at least 100 ms.");

            if (ReconnectInterval < 100)
                throw new ArgumentOutOfRangeException(nameof(ReconnectInterval), "Reconnect interval must be at least 100 ms.");

            if (!Enum.IsDefined(typeof(LogLevelValue), LogLevel))
                throw new ArgumentException("Unknown log level.", nameof(LogLevel));
        }
    }
}
