using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace Pult
{
    /// <summary>
    /// Проверяет наличие репозитория непосредственно в папке проекта.
    /// Наличие .git определяется без запуска Git; установленный Git используется
    /// только для чтения имени текущей ветки.
    /// </summary>
    public static class GitChecker
    {
        public static GitInfo Check(string folder)
        {
            GitInfo info = new GitInfo();
            string path = (folder ?? "").Trim();
            if (path.Length >= 2 && path[0] == '"' && path[path.Length - 1] == '"')
            {
                path = path.Substring(1, path.Length - 2).Trim();
            }
            if (path.Length == 0)
            {
                info.Presence = GitPresence.MissingFolder;
                info.Detail = "Папка проекта не указана.";
                return info;
            }
            try
            {
                path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path));
            }
            catch (Exception ex)
            {
                info.Presence = GitPresence.MissingFolder;
                info.Detail = "Некорректный путь: " + ex.Message;
                return info;
            }
            if (!Directory.Exists(path))
            {
                info.Presence = GitPresence.MissingFolder;
                info.Detail = "Папка проекта не найдена.";
                return info;
            }

            string dotGitDirectory = Path.Combine(path, ".git");
            string dotGitFile = Path.Combine(path, ".git");
            if (!Directory.Exists(dotGitDirectory) && !File.Exists(dotGitFile))
            {
                info.Presence = GitPresence.NotRepository;
                info.Detail = "В папке проекта нет .git.";
                return info;
            }

            info.Presence = GitPresence.Repository;
            info.Detail = "Репозиторий найден.";
            try
            {
                string error;
                string branch = RunGit(path, "rev-parse --abbrev-ref HEAD", out error);
                if (string.IsNullOrEmpty(branch))
                {
                    // В только что созданном репозитории без коммитов HEAD ещё не существует,
                    // но символическое имя ветки (main/master) уже известно.
                    branch = RunGit(path, "symbolic-ref --short HEAD", out error);
                }
                if (!string.IsNullOrEmpty(branch))
                {
                    info.Branch = branch == "HEAD" ? "отделённый HEAD" : branch;
                }
                else
                {
                    info.Detail = string.IsNullOrEmpty(error.Trim())
                        ? "Не удалось определить ветку."
                        : "Git: " + error.Trim();
                }
            }
            catch (Exception ex)
            {
                // .git на месте, но сам Git может быть не установлен или недоступен.
                info.Detail = "Git не запущен: " + ex.Message;
            }
            return info;
        }

        private static string RunGit(string folder, string arguments, out string error)
        {
            error = "";
            ProcessStartInfo start = new ProcessStartInfo();
            start.FileName = "git";
            start.Arguments = arguments;
            start.WorkingDirectory = folder;
            start.UseShellExecute = false;
            start.CreateNoWindow = true;
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;
            start.StandardOutputEncoding = Encoding.UTF8;
            start.StandardErrorEncoding = Encoding.UTF8;
            using (Process process = new Process())
            {
                process.StartInfo = start;
                process.Start();
                string output = process.StandardOutput.ReadToEnd();
                error = process.StandardError.ReadToEnd();
                if (!process.WaitForExit(3000))
                {
                    try { process.Kill(); } catch { }
                    error = "Git не ответил вовремя.";
                    return null;
                }
                if (process.ExitCode != 0)
                {
                    return null;
                }
                return output.Trim();
            }
        }
    }
}
