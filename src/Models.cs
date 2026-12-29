using System;
using System.Collections.Generic;

namespace Pult
{
    /// <summary>
    /// Описание одной программы. Это единственный контракт между панелью и программой:
    /// папка проекта, команда запуска и необязательный адрес веб-интерфейса.
    /// </summary>
    public sealed class ProgramProfile
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Folder { get; set; }
        public string Command { get; set; }
        public string WorkingDirectory { get; set; }
        public string WebUrl { get; set; }
        /// <summary>Порты, которые программа обычно слушает (для карточки и проверки конфликтов).</summary>
        public List<int> Ports { get; set; }
        public string Accent { get; set; }

        public ProgramProfile()
        {
            Id = "";
            Name = "";
            Folder = "";
            Command = "";
            WorkingDirectory = "";
            WebUrl = "";
            Ports = new List<int>();
            Accent = "";
        }

        public ProgramProfile Clone()
        {
            ProgramProfile copy = new ProgramProfile();
            copy.Id = Id;
            copy.Name = Name;
            copy.Folder = Folder;
            copy.Command = Command;
            copy.WorkingDirectory = WorkingDirectory;
            copy.WebUrl = WebUrl;
            copy.Ports = new List<int>(Ports ?? new List<int>());
            copy.Accent = Accent;
            return copy;
        }
    }

    public sealed class PanelConfig
    {
        public int SchemaVersion { get; set; }
        public List<ProgramProfile> Programs { get; set; }

        public PanelConfig()
        {
            SchemaVersion = 1;
            Programs = new List<ProgramProfile>();
        }
    }

    public sealed class RunRecord
    {
        public string JobName { get; set; }
        public int Pid { get; set; }
        public DateTime StartedUtc { get; set; }
        public long RootCreationTicks { get; set; }
        public List<ProcessIdentity> Processes { get; set; }

        public RunRecord()
        {
            JobName = "";
            Processes = new List<ProcessIdentity>();
        }
    }

    /// <summary>
    /// PID вместе со временем создания процесса. Время создания защищает от ошибки,
    /// если Windows успела повторно выдать тот же PID другому процессу.
    /// </summary>
    public sealed class ProcessIdentity
    {
        public int Pid { get; set; }
        public long CreationTicks { get; set; }

        public ProcessIdentity()
        {
        }

        public ProcessIdentity(int pid, long creationTicks)
        {
            Pid = pid;
            CreationTicks = creationTicks;
        }
    }

    public sealed class PanelState
    {
        public Dictionary<string, RunRecord> Runs { get; set; }

        public PanelState()
        {
            Runs = new Dictionary<string, RunRecord>();
        }
    }

    public enum RunState
    {
        Stopped,
        Running,
        Error
    }

    public sealed class RuntimeInfo
    {
        public RunState State { get; private set; }
        public string Error { get; private set; }
        public DateTime? StartedAt { get; private set; }
        public int Pid { get; private set; }

        public RuntimeInfo(RunState state, string error, DateTime? startedAt, int pid)
        {
            State = state;
            Error = error ?? "";
            StartedAt = startedAt;
            Pid = pid;
        }

        public static RuntimeInfo Stopped()
        {
            return new RuntimeInfo(RunState.Stopped, "", null, 0);
        }

        public static RuntimeInfo Running(DateTime startedAt, int pid)
        {
            return new RuntimeInfo(RunState.Running, "", startedAt, pid);
        }

        public static RuntimeInfo FromError(string message)
        {
            return new RuntimeInfo(RunState.Error, message ?? "", null, 0);
        }
    }

    public sealed class OperationResult
    {
        public bool Success { get; private set; }
        public string Message { get; private set; }
        public RuntimeInfo Info { get; private set; }

        public OperationResult(bool success, string message, RuntimeInfo info)
        {
            Success = success;
            Message = message ?? "";
            Info = info ?? RuntimeInfo.Stopped();
        }
    }

    public enum GitPresence
    {
        Unknown,
        Checking,
        NotRepository,
        Repository,
        MissingFolder,
        CheckFailed
    }

    public sealed class GitInfo
    {
        public GitPresence Presence { get; set; }
        public string Branch { get; set; }
        public string Detail { get; set; }

        public GitInfo()
        {
            Presence = GitPresence.Unknown;
            Branch = "";
            Detail = "";
        }

        public static GitInfo Checking()
        {
            GitInfo info = new GitInfo();
            info.Presence = GitPresence.Checking;
            return info;
        }
    }
}
