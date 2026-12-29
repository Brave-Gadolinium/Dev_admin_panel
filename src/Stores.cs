using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Pult
{
    public sealed class ConfigStore
    {
        public string DataDir { get; private set; }
        public string ConfigPath { get; private set; }
        public string LastWarning { get; private set; }

        public ConfigStore(string dataDir)
        {
            DataDir = Path.GetFullPath(dataDir);
            ConfigPath = Path.Combine(DataDir, "config.json");
            LastWarning = "";
        }

        public PanelConfig Load()
        {
            LastWarning = "";
            if (!File.Exists(ConfigPath))
            {
                return new PanelConfig();
            }

            try
            {
                string json = File.ReadAllText(ConfigPath, Encoding.UTF8);
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                PanelConfig config = serializer.Deserialize<PanelConfig>(json);
                if (config == null)
                {
                    throw new InvalidDataException("Файл настроек пуст.");
                }
                if (config.Programs == null)
                {
                    config.Programs = new List<ProgramProfile>();
                }
                Normalize(config);
                return config;
            }
            catch (Exception ex)
            {
                string backupName = "config.corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json";
                string backupPath = Path.Combine(DataDir, backupName);
                try
                {
                    Directory.CreateDirectory(DataDir);
                    File.Copy(ConfigPath, backupPath, true);
                    LastWarning = "Не удалось прочитать настройки: " + ex.Message +
                        "\r\nИсправный файл сохранён как: " + backupPath +
                        "\r\nПанель запущена с пустым списком программ.";
                }
                catch (Exception copyError)
                {
                    LastWarning = "Не удалось прочитать настройки: " + ex.Message +
                        "\r\nНе удалось создать резервную копию: " + copyError.Message;
                }
                return new PanelConfig();
            }
        }

        public void Save(PanelConfig config)
        {
            Normalize(config);
            Directory.CreateDirectory(DataDir);
            string json = JsonUtil.ConfigToJson(config);
            WriteAtomic(ConfigPath, json);
        }

        public static void Normalize(PanelConfig config)
        {
            if (config.Programs == null)
            {
                config.Programs = new List<ProgramProfile>();
            }
            if (config.SchemaVersion <= 0)
            {
                config.SchemaVersion = 1;
            }

            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ProgramProfile p in config.Programs)
            {
                if (p == null)
                {
                    continue;
                }
                p.Id = (p.Id ?? "").Trim();
                if (p.Id.Length == 0 || ids.Contains(p.Id))
                {
                    p.Id = Guid.NewGuid().ToString("D");
                }
                ids.Add(p.Id);
                p.Name = (p.Name ?? "").Trim();
                if (p.Name.Length == 0)
                {
                    p.Name = "Без названия";
                }
                p.Folder = CleanPath(p.Folder);
                p.Command = (p.Command ?? "").Trim();
                p.WorkingDirectory = CleanPath(p.WorkingDirectory);
                string normalizedUrl = UrlHelper.NormalizeWebUrl(p.WebUrl);
                p.WebUrl = normalizedUrl ?? "";
                List<int> cleanPorts = new List<int>();
                if (p.Ports != null)
                {
                    foreach (int port in p.Ports)
                    {
                        if (port >= 1 && port <= 65535 && !cleanPorts.Contains(port))
                        {
                            cleanPorts.Add(port);
                        }
                    }
                }
                p.Ports = cleanPorts;
                if (!UrlHelper.IsAccent(p.Accent))
                {
                    p.Accent = UrlHelper.DefaultAccents[0];
                }
            }
            config.Programs.RemoveAll(delegate(ProgramProfile p) { return p == null; });
        }

        private static string CleanPath(string value)
        {
            string result = (value ?? "").Trim();
            if (result.Length >= 2 && result[0] == '"' && result[result.Length - 1] == '"')
            {
                result = result.Substring(1, result.Length - 2).Trim();
            }
            return result;
        }

        public static void WriteAtomic(string path, string content)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            string temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
            string backup = path + ".bak";
            File.WriteAllText(temp, content, new UTF8Encoding(false));
            try
            {
                if (File.Exists(path))
                {
                    try
                    {
                        File.Replace(temp, path, backup, true);
                    }
                    catch (PlatformNotSupportedException)
                    {
                        File.Copy(temp, path, true);
                        File.Delete(temp);
                    }
                }
                else
                {
                    File.Move(temp, path);
                }
            }
            finally
            {
                if (File.Exists(temp))
                {
                    try { File.Delete(temp); } catch { }
                }
            }
        }
    }

    public static class UrlHelper
    {
        public static readonly string[] DefaultAccents = new string[]
        {
            "#4F46E5", "#0D9488", "#D97706", "#E11D48", "#2563EB", "#7C3AED"
        };

        public static bool IsAccent(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length != 7 || value[0] != '#')
            {
                return false;
            }
            for (int i = 1; i < value.Length; i++)
            {
                char c = value[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Возвращает нормализованный http/https-адрес либо null, если адрес некорректен.
        /// Пустая строка считается допустимым отсутствием адреса и возвращается как "".
        /// </summary>
        public static string NormalizeWebUrl(string raw)
        {
            string value = (raw ?? "").Trim();
            if (value.Length == 0)
            {
                return "";
            }
            if (value.IndexOf("://", StringComparison.Ordinal) < 0)
            {
                value = "http://" + value;
            }
            Uri uri;
            if (!Uri.TryCreate(value, UriKind.Absolute, out uri))
            {
                return null;
            }
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            if (string.IsNullOrEmpty(uri.Host))
            {
                return null;
            }
            return uri.AbsoluteUri;
        }
    }

    public sealed class StateStore
    {
        public string StatePath { get; private set; }

        public StateStore(string dataDir)
        {
            StatePath = Path.Combine(Path.GetFullPath(dataDir), "state.json");
        }

        public PanelState Load()
        {
            if (!File.Exists(StatePath))
            {
                return new PanelState();
            }
            try
            {
                string json = File.ReadAllText(StatePath, Encoding.UTF8);
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                PanelState state = serializer.Deserialize<PanelState>(json);
                if (state == null || state.Runs == null)
                {
                    return new PanelState();
                }
                return state;
            }
            catch
            {
                // Повреждённое состояние не должно мешать запуску панели.
                return new PanelState();
            }
        }

        public void Save(PanelState state)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StatePath));
            ConfigStore.WriteAtomic(StatePath, JsonUtil.StateToJson(state));
        }
    }
}
