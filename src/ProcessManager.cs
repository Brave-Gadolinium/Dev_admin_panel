using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Pult
{
    /// <summary>
    /// Управляет только теми процессами, которые запустила панель.
    /// Каждый запуск получает собственный именованный Job Object: это позволяет
    /// надёжно остановить всё дерево процессов. Job создаётся без KILL_ON_JOB_CLOSE,
    /// поэтому закрытие или удаление панели никогда не завершает работающие программы.
    /// После перезапуска панели дерево находится по сохранённому снимку PID + времени
    /// создания процессов, поэтому остановка работает и для ранее запущенных программ.
    /// </summary>
    public sealed class ProcessManager : IDisposable
    {
        private const uint FILE_APPEND_DATA = 0x00000004;
        private const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;
        private const int MaxLogBytes = 2 * 1024 * 1024;

        private readonly object _sync = new object();
        private readonly string _dataDir;
        private readonly string _logsDir;
        private readonly StateStore _stateStore;
        private readonly Dictionary<string, RunRecord> _runs = new Dictionary<string, RunRecord>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, IntPtr> _rootHandles = new Dictionary<string, IntPtr>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, IntPtr> _jobHandles = new Dictionary<string, IntPtr>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _lastErrors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private bool _disposed;

        public ProcessManager(string dataDir)
        {
            _dataDir = Path.GetFullPath(dataDir);
            _logsDir = Path.Combine(_dataDir, "logs");
            _stateStore = new StateStore(_dataDir);
            PanelState state = _stateStore.Load();
            if (state.Runs != null)
            {
                foreach (KeyValuePair<string, RunRecord> pair in state.Runs)
                {
                    RunRecord run = pair.Value;
                    if (run == null || string.IsNullOrEmpty(pair.Key)) continue;
                    if (string.IsNullOrEmpty(run.JobName) && run.Processes == null && run.Pid <= 0) continue;
                    if (run.Processes == null) run.Processes = new List<ProcessIdentity>();
                    if (run.JobName == null) run.JobName = "";
                    _runs[pair.Key] = run;
                }
            }
        }

        public string DataDir
        {
            get { return _dataDir; }
        }

        public string GetLogPath(string id)
        {
            return Path.Combine(_logsDir, SafeFileStem(id) + ".log");
        }

        public OperationResult Start(ProgramProfile profile)
        {
            lock (_sync)
            {
                ThrowIfDisposed();
                if (profile == null || string.IsNullOrEmpty(profile.Id))
                {
                    return new OperationResult(false, "Не указан профиль программы.", RuntimeInfo.FromError("Не указан профиль программы."));
                }

                string id = profile.Id;
                if (_runs.ContainsKey(id))
                {
                    RuntimeInfo existing = GetStatus(id);
                    if (_runs.ContainsKey(id))
                    {
                        string already = existing.State == RunState.Running
                            ? "Программа уже запущена."
                            : "Не удалось проверить состояние предыдущего запуска. Попробуйте остановить программу.";
                        return new OperationResult(false, already, existing);
                    }
                }
                _lastErrors.Remove(id);

                string logPath = GetLogPath(id);
                try
                {
                    Directory.CreateDirectory(_logsDir);
                    RotateLog(logPath);
                }
                catch (Exception ex)
                {
                    return FailStart(id, "Не удалось подготовить журнал: " + ex.Message, logPath);
                }

                string folder = ExpandPath(profile.Folder);
                if (folder.Length == 0 || !Directory.Exists(folder))
                {
                    return FailStart(id, "Папка проекта не найдена: " + ((profile.Folder ?? "").Trim()), logPath);
                }
                string command = (profile.Command ?? "").Trim();
                if (command.Length == 0)
                {
                    return FailStart(id, "Не задана команда запуска.", logPath);
                }
                if (command.IndexOf('\r') >= 0 || command.IndexOf('\n') >= 0)
                {
                    return FailStart(id, "Команда запуска должна быть одной строкой.", logPath);
                }
                string workingDir = ExpandPath(profile.WorkingDirectory);
                if (workingDir.Length == 0)
                {
                    workingDir = folder;
                }
                if (!Directory.Exists(workingDir))
                {
                    return FailStart(id, "Рабочая папка не найдена: " + workingDir, logPath);
                }

                AppendLog(logPath, "=== Пульт: запуск " + DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss") + " ===\r\n" +
                    "Команда: " + command + "\r\nПапка: " + workingDir + "\r\n\r\n");

                string stem = SafeFileStem(id);
                if (stem.Length > 60)
                {
                    stem = stem.Substring(0, 60);
                }
                string jobName = "Local\\PultJob_" + stem + "_" + Guid.NewGuid().ToString("N");
                IntPtr hJob = IntPtr.Zero;
                IntPtr hLog = IntPtr.Zero;
                IntPtr hNul = IntPtr.Zero;
                IntPtr processHandle = IntPtr.Zero;
                IntPtr threadHandle = IntPtr.Zero;
                bool keepJobHandle = false;
                try
                {
                    hJob = NativeProcess.CreateJobObject(IntPtr.Zero, jobName);
                    if (hJob == IntPtr.Zero)
                    {
                        throw new Win32Exception(Marshal.GetLastWin32Error(), "Не удалось создать группу процессов");
                    }

                    NativeProcess.SECURITY_ATTRIBUTES sa = new NativeProcess.SECURITY_ATTRIBUTES();
                    sa.nLength = Marshal.SizeOf(typeof(NativeProcess.SECURITY_ATTRIBUTES));
                    sa.bInheritHandle = true;
                    uint share = NativeProcess.FILE_SHARE_READ | NativeProcess.FILE_SHARE_WRITE | NativeProcess.FILE_SHARE_DELETE;
                    hLog = NativeProcess.CreateFile(logPath, FILE_APPEND_DATA, share, ref sa,
                        NativeProcess.OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, IntPtr.Zero);
                    if (hLog == new IntPtr(-1))
                    {
                        hLog = IntPtr.Zero;
                        throw new Win32Exception(Marshal.GetLastWin32Error(), "Не удалось открыть журнал процесса");
                    }
                    hNul = NativeProcess.CreateFile("NUL", NativeProcess.GENERIC_READ, share, ref sa,
                        NativeProcess.OPEN_EXISTING, 0, IntPtr.Zero);
                    if (hNul == new IntPtr(-1))
                    {
                        hNul = IntPtr.Zero;
                        throw new Win32Exception(Marshal.GetLastWin32Error(), "Не удалось открыть NUL");
                    }

                    string comspec = Environment.GetEnvironmentVariable("ComSpec");
                    if (string.IsNullOrEmpty(comspec) || !File.Exists(comspec))
                    {
                        comspec = Path.Combine(Environment.SystemDirectory, "cmd.exe");
                    }
                    StringBuilder commandLine = new StringBuilder();
                    // chcp 65001 переводит собственные сообщения cmd.exe в UTF-8, чтобы
                    // диагностика в журнале читалась по-русски, а не как cp866-мусор.
                    commandLine.Append('"').Append(comspec).Append("\" /d /s /c \"chcp 65001>nul & ").Append(command).Append('"');

                    NativeProcess.STARTUPINFO startup = new NativeProcess.STARTUPINFO();
                    startup.cb = Marshal.SizeOf(typeof(NativeProcess.STARTUPINFO));
                    startup.dwFlags = NativeProcess.STARTF_USESTDHANDLES;
                    startup.hStdInput = hNul;
                    startup.hStdOutput = hLog;
                    startup.hStdError = hLog;
                    NativeProcess.PROCESS_INFORMATION pi;
                    bool created = NativeProcess.CreateProcess(null, commandLine, IntPtr.Zero, IntPtr.Zero, true,
                        NativeProcess.CREATE_SUSPENDED | NativeProcess.CREATE_NO_WINDOW, IntPtr.Zero,
                        workingDir, ref startup, out pi);
                    if (!created)
                    {
                        throw new Win32Exception(Marshal.GetLastWin32Error(), "Не удалось запустить команду");
                    }
                    processHandle = pi.hProcess;
                    threadHandle = pi.hThread;

                    if (!NativeProcess.AssignProcessToJobObject(hJob, processHandle))
                    {
                        int assignError = Marshal.GetLastWin32Error();
                        NativeProcess.TerminateProcess(processHandle, 1);
                        throw new Win32Exception(assignError, "Не удалось изолировать процесс");
                    }
                    if (NativeProcess.ResumeThread(threadHandle) == uint.MaxValue)
                    {
                        int resumeError = Marshal.GetLastWin32Error();
                        NativeProcess.TerminateProcess(processHandle, 1);
                        throw new Win32Exception(resumeError, "Не удалось запустить основной поток процесса");
                    }
                    NativeProcess.CloseHandle(threadHandle);
                    threadHandle = IntPtr.Zero;

                    long rootTicks = 0;
                    long? ticksResult = ProcessTree.GetCreationTicksFromHandle(processHandle);
                    if (ticksResult.HasValue) rootTicks = ticksResult.Value;

                    RunRecord run = new RunRecord();
                    run.JobName = jobName;
                    run.Pid = (int)pi.dwProcessId;
                    run.StartedUtc = DateTime.UtcNow;
                    run.RootCreationTicks = rootTicks;
                    run.Processes = new List<ProcessIdentity>();
                    if (rootTicks > 0)
                    {
                        run.Processes.Add(new ProcessIdentity(run.Pid, rootTicks));
                    }
                    _runs[id] = run;
                    _rootHandles[id] = processHandle;
                    processHandle = IntPtr.Zero; // теперь владеет _rootHandles
                    CloseJobHandleLocked(id);
                    _jobHandles[id] = hJob;
                    keepJobHandle = true;
                    SaveStateLocked();
                }
                catch (Exception ex)
                {
                    if (threadHandle != IntPtr.Zero) NativeProcess.CloseHandle(threadHandle);
                    if (processHandle != IntPtr.Zero) NativeProcess.CloseHandle(processHandle);
                    string message = ex is Win32Exception ? ex.Message : ("Не удалось запустить программу: " + ex.Message);
                    return FailStart(id, message, logPath);
                }
                finally
                {
                    if (hJob != IntPtr.Zero && !keepJobHandle) NativeProcess.CloseHandle(hJob);
                    if (hLog != IntPtr.Zero) NativeProcess.CloseHandle(hLog);
                    if (hNul != IntPtr.Zero) NativeProcess.CloseHandle(hNul);
                }

                // Даём оболочке короткое время, чтобы отловить самые частые ошибки запуска
                // (команда не найдена, синтаксическая ошибка). Остальные сбои увидит таймер UI.
                Thread.Sleep(180);
                RuntimeInfo info = GetStatus(id);
                if (info.State == RunState.Error)
                {
                    return new OperationResult(false, info.Error, info);
                }
                if (info.State == RunState.Running)
                {
                    return new OperationResult(true, "", info);
                }
                return new OperationResult(true, "Команда выполнена и завершилась.", info);
            }
        }

        public OperationResult Stop(string id)
        {
            lock (_sync)
            {
                ThrowIfDisposed();
                if (string.IsNullOrEmpty(id))
                {
                    return new OperationResult(false, "Не указан профиль программы.", RuntimeInfo.Stopped());
                }
                RunRecord run;
                if (!_runs.TryGetValue(id, out run))
                {
                    CloseRootHandleLocked(id);
                    CloseJobHandleLocked(id);
                    _lastErrors.Remove(id);
                    return new OperationResult(true, "", RuntimeInfo.Stopped());
                }
                string logPath = GetLogPath(id);
                IntPtr hJob;
                if (!_jobHandles.TryGetValue(id, out hJob))
                {
                    hJob = NativeProcess.OpenJobObject(NativeProcess.JOB_OBJECT_ALL_ACCESS, false, run.JobName);
                    if (hJob != IntPtr.Zero)
                    {
                        _jobHandles[id] = hJob;
                    }
                }

                if (hJob != IntPtr.Zero)
                {
                    if (!NativeProcess.TerminateJobObject(hJob, 1))
                    {
                        int terminateError = Marshal.GetLastWin32Error();
                        string terminateMessage = "Не удалось остановить программу: " + Win32Message(terminateError);
                        return new OperationResult(false, terminateMessage, RuntimeInfo.FromError(terminateMessage));
                    }
                    bool ended = false;
                    for (int i = 0; i < 60; i++)
                    {
                        NativeProcess.JOBOBJECT_BASIC_ACCOUNTING_INFORMATION accounting;
                        uint returned;
                        if (NativeProcess.QueryInformationJobObject(hJob, NativeProcess.JobObjectBasicAccountingInformation,
                            out accounting, (uint)Marshal.SizeOf(typeof(NativeProcess.JOBOBJECT_BASIC_ACCOUNTING_INFORMATION)), out returned) &&
                            accounting.ActiveProcesses == 0)
                        {
                            ended = true;
                            break;
                        }
                        Thread.Sleep(50);
                    }
                    if (!ended)
                    {
                        string still = "Не удалось подтвердить остановку всех процессов. Повторите попытку или закройте программу вручную.";
                        return new OperationResult(false, still, RuntimeInfo.FromError(still));
                    }
                    CloseRootHandleLocked(id);
                    CloseJobHandleLocked(id);
                    _runs.Remove(id);
                    _lastErrors.Remove(id);
                    SaveStateLocked();
                    AppendLog(logPath, "\r\n=== Пульт: программа остановлена " + DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss") + " ===\r\n");
                    return new OperationResult(true, "", RuntimeInfo.Stopped());
                }

                // Панель была закрыта, поэтому именованной группы процессов больше нет.
                // Останавливаем только проверенные процессы из сохранённого дерева.
                return StopByProcessSnapshotLocked(id, run, logPath);
            }
        }

        public RuntimeInfo GetStatus(string id)
        {
            lock (_sync)
            {
                if (string.IsNullOrEmpty(id))
                {
                    return RuntimeInfo.Stopped();
                }
                RunRecord run;
                if (!_runs.TryGetValue(id, out run))
                {
                    string last;
                    if (_lastErrors.TryGetValue(id, out last))
                    {
                        return RuntimeInfo.FromError(last);
                    }
                    return RuntimeInfo.Stopped();
                }
                return GetStatusLocked(id, run);
            }
        }

        /// <summary>
        /// Проверяет, кому принадлежит локальный TCP-порт: процессу из дерева
        /// указанной карточки, другой карточке или посторонней программе.
        /// Используется перед открытием веб-интерфейса, чтобы не показать чужой сервис.
        /// </summary>
        public WebEndpointInfo InspectWebEndpoint(string id, int port)
        {
            WebEndpointInfo info = new WebEndpointInfo();
            info.Port = port;
            if (port <= 0 || port > 65535)
            {
                return info;
            }
            info.OwnerPids = TcpPortInspector.GetListeningProcessIds(port);
            if (info.OwnerPids.Count == 0)
            {
                return info;
            }
            bool own = false;
            string otherId = "";
            lock (_sync)
            {
                own = IsEndpointOwnedByRunLocked(id, info.OwnerPids);
                if (!own)
                {
                    foreach (KeyValuePair<string, RunRecord> pair in _runs)
                    {
                        if (string.Equals(pair.Key, id, StringComparison.OrdinalIgnoreCase)) continue;
                        if (IsEndpointOwnedByRunLocked(pair.Key, info.OwnerPids))
                        {
                            otherId = pair.Key;
                            break;
                        }
                    }
                }
            }
            info.OwnerNames = DescribeListeningProcesses(info.OwnerPids);
            if (own)
            {
                info.State = WebEndpointState.Own;
            }
            else
            {
                info.State = WebEndpointState.Foreign;
                info.OtherProgramId = otherId;
            }
            return info;
        }

        private bool IsEndpointOwnedByRunLocked(string id, List<int> listenerPids)
        {
            RunRecord run;
            if (string.IsNullOrEmpty(id) || !_runs.TryGetValue(id, out run) || run == null)
            {
                return false;
            }
            List<ProcessIdentity> alive = ProcessTree.Capture(run.Pid, run.RootCreationTicks, run.Processes);
            foreach (ProcessIdentity identity in alive)
            {
                if (listenerPids.Contains(identity.Pid))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Один пассивный срез сети для всех карточек: объявленные порты, кто их слушает
        /// и какие TCP-соединения открыты процессами каждого запуска панели.
        /// </summary>
        public Dictionary<string, ProgramNetworkInfo> InspectNetworks(IList<ProgramProfile> profiles)
        {
            Dictionary<string, ProgramNetworkInfo> result =
                new Dictionary<string, ProgramNetworkInfo>(StringComparer.OrdinalIgnoreCase);
            List<ProgramProfile> list = new List<ProgramProfile>();
            Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (profiles != null)
            {
                foreach (ProgramProfile profile in profiles)
                {
                    if (profile == null || string.IsNullOrEmpty(profile.Id) || result.ContainsKey(profile.Id)) continue;
                    ProgramNetworkInfo info = new ProgramNetworkInfo();
                    info.ProgramId = profile.Id;
                    List<int> declared = profile.Ports ?? new List<int>();
                    List<int> seen = new List<int>();
                    foreach (int port in declared)
                    {
                        if (port < 1 || port > 65535 || seen.Contains(port)) continue;
                        seen.Add(port);
                        NetworkPortInfo portInfo = new NetworkPortInfo();
                        portInfo.Port = port;
                        info.Ports.Add(portInfo);
                    }
                    result[profile.Id] = info;
                    list.Add(profile);
                    names[profile.Id] = profile.Name ?? "";
                }
            }

            Dictionary<string, List<int>> ownedPids = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            lock (_sync)
            {
                foreach (ProgramProfile profile in list)
                {
                    List<int> pids = new List<int>();
                    RunRecord run;
                    if (_runs.TryGetValue(profile.Id, out run) && run != null)
                    {
                        foreach (ProcessIdentity identity in ProcessTree.Capture(run.Pid, run.RootCreationTicks, run.Processes))
                        {
                            if (!pids.Contains(identity.Pid)) pids.Add(identity.Pid);
                        }
                    }
                    ownedPids[profile.Id] = pids;
                }
            }

            try
            {
                List<NetworkSocketInfo> all = TcpPortInspector.GetAllConnections();
                Dictionary<int, string> processNames = new Dictionary<int, string>();
                foreach (NetworkSocketInfo socket in all)
                {
                    string name;
                    if (!processNames.TryGetValue(socket.Pid, out name))
                    {
                        name = DescribeProcessName(socket.Pid);
                        processNames[socket.Pid] = name;
                    }
                    socket.ProcessName = name;
                }

                foreach (ProgramProfile profile in list)
                {
                    ProgramNetworkInfo info = result[profile.Id];
                    List<int> owned = ownedPids[profile.Id];
                    List<int> localListeningPorts = new List<int>();
                    foreach (NetworkSocketInfo socket in all)
                    {
                        if (!owned.Contains(socket.Pid)) continue;
                        info.Sockets.Add(socket);
                        if (socket.IsListening && !localListeningPorts.Contains(socket.LocalPort))
                        {
                            localListeningPorts.Add(socket.LocalPort);
                        }
                    }
                    foreach (NetworkSocketInfo socket in info.Sockets)
                    {
                        if (!socket.IsListening)
                        {
                            socket.Inbound = localListeningPorts.Contains(socket.LocalPort);
                        }
                    }

                    foreach (NetworkPortInfo portInfo in info.Ports)
                    {
                        bool own = false;
                        bool other = false;
                        foreach (NetworkSocketInfo socket in all)
                        {
                            if (socket.LocalPort != portInfo.Port || !socket.IsListening) continue;
                            portInfo.Listeners.Add(socket);
                            if (owned.Contains(socket.Pid))
                            {
                                own = true;
                            }
                            else
                            {
                                foreach (ProgramProfile otherProfile in list)
                                {
                                    if (otherProfile.Id == profile.Id) continue;
                                    if (ownedPids[otherProfile.Id].Contains(socket.Pid))
                                    {
                                        other = true;
                                        if (string.IsNullOrEmpty(portInfo.OtherProgramId))
                                        {
                                            portInfo.OtherProgramId = otherProfile.Id;
                                            portInfo.OtherProgramName = names[otherProfile.Id];
                                        }
                                    }
                                }
                            }
                        }
                        if (portInfo.Listeners.Count == 0)
                        {
                            portInfo.State = PortUsageState.Free;
                        }
                        else if (own)
                        {
                            portInfo.State = PortUsageState.Own;
                        }
                        else if (other)
                        {
                            portInfo.State = PortUsageState.OtherProgram;
                        }
                        else
                        {
                            portInfo.State = PortUsageState.Foreign;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                foreach (ProgramNetworkInfo info in result.Values)
                {
                    info.Error = ex.Message ?? "системная таблица TCP недоступна";
                    foreach (NetworkPortInfo portInfo in info.Ports)
                    {
                        portInfo.State = PortUsageState.Unknown;
                        portInfo.Listeners.Clear();
                    }
                }
            }
            return result;
        }

        private static string DescribeProcessName(int pid)
        {
            try
            {
                using (Process process = Process.GetProcessById(pid))
                {
                    return process.ProcessName ?? "";
                }
            }
            catch
            {
                return "";
            }
        }

        private static List<string> DescribeListeningProcesses(List<int> pids)
        {
            List<string> names = new List<string>();
            foreach (int pid in pids)
            {
                string name = "PID " + pid;
                try
                {
                    using (Process process = Process.GetProcessById(pid))
                    {
                        if (!string.IsNullOrEmpty(process.ProcessName))
                        {
                            name = process.ProcessName + " (PID " + pid + ")";
                        }
                    }
                }
                catch
                {
                }
                names.Add(name);
            }
            return names;
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }
                // Перед закрытием описателей сохраняем максимально свежий снимок дерева:
                // он понадобится новой копии панели для повторного подключения и остановки.
                foreach (KeyValuePair<string, RunRecord> pair in _runs)
                {
                    try
                    {
                        List<ProcessIdentity> alive = ProcessTree.Capture(pair.Value.Pid, pair.Value.RootCreationTicks, pair.Value.Processes);
                        if (alive.Count > 0)
                        {
                            pair.Value.Processes = alive;
                        }
                    }
                    catch
                    {
                    }
                }
                if (_runs.Count > 0)
                {
                    SaveStateLocked();
                }
                _disposed = true;
                // Закрываем только свои описатели. Job не имеет KILL_ON_JOB_CLOSE,
                // поэтому процессы продолжают работать и после выхода из панели.
                foreach (KeyValuePair<string, IntPtr> pair in _rootHandles)
                {
                    if (pair.Value != IntPtr.Zero)
                    {
                        NativeProcess.CloseHandle(pair.Value);
                    }
                }
                _rootHandles.Clear();
                foreach (KeyValuePair<string, IntPtr> pair in _jobHandles)
                {
                    if (pair.Value != IntPtr.Zero)
                    {
                        NativeProcess.CloseHandle(pair.Value);
                    }
                }
                _jobHandles.Clear();
            }
        }

        private RuntimeInfo GetStatusLocked(string id, RunRecord run)
        {
            IntPtr hJob;
            if (!_jobHandles.TryGetValue(id, out hJob))
            {
                hJob = NativeProcess.OpenJobObject(NativeProcess.JOB_OBJECT_ALL_ACCESS, false, run.JobName);
                if (hJob == IntPtr.Zero)
                {
                    // Job исчез вместе с закрытием прошлой копии панели — это нормально.
                    // Ищем процесс по сохранённым PID и времени создания.
                    return GetStatusByProcessSnapshotLocked(id, run);
                }
                _jobHandles[id] = hJob;
            }

            NativeProcess.JOBOBJECT_BASIC_ACCOUNTING_INFORMATION accounting;
            uint returned;
            if (!NativeProcess.QueryInformationJobObject(hJob, NativeProcess.JobObjectBasicAccountingInformation,
                out accounting, (uint)Marshal.SizeOf(typeof(NativeProcess.JOBOBJECT_BASIC_ACCOUNTING_INFORMATION)), out returned))
            {
                return RuntimeInfo.FromError("Не удалось получить состояние процесса: " + Win32Message(Marshal.GetLastWin32Error()));
            }
            if (accounting.ActiveProcesses > 0)
            {
                UpdateSnapshotLocked(run);
                return RuntimeInfo.Running(run.StartedUtc.ToLocalTime(), run.Pid);
            }
            return FinishFinishedJobLocked(id, run, GetLogPath(id), true);
        }

        private RuntimeInfo GetStatusByProcessSnapshotLocked(string id, RunRecord run)
        {
            List<ProcessIdentity> alive = ProcessTree.Capture(run.Pid, run.RootCreationTicks, run.Processes);
            if (alive.Count == 0)
            {
                CloseRootHandleLocked(id);
                CloseJobHandleLocked(id);
                _runs.Remove(id);
                SaveStateLocked();
                return RuntimeInfo.Stopped();
            }
            if (!ProcessTree.SameList(alive, run.Processes))
            {
                run.Processes = alive;
                SaveStateLocked();
            }
            return RuntimeInfo.Running(run.StartedUtc.ToLocalTime(), run.Pid);
        }

        private void UpdateSnapshotLocked(RunRecord run)
        {
            try
            {
                List<ProcessIdentity> alive = ProcessTree.Capture(run.Pid, run.RootCreationTicks, run.Processes);
                if (alive.Count > 0 && !ProcessTree.SameList(alive, run.Processes))
                {
                    run.Processes = alive;
                    SaveStateLocked();
                }
            }
            catch
            {
                // Снимок дерева — только резерв для будущего переподключения.
            }
        }

        private OperationResult StopByProcessSnapshotLocked(string id, RunRecord run, string logPath)
        {
            for (int round = 0; round < 8; round++)
            {
                List<ProcessIdentity> alive = ProcessTree.Capture(run.Pid, run.RootCreationTicks, run.Processes);
                if (alive.Count == 0)
                {
                    break;
                }
                run.Processes = alive;
                for (int i = alive.Count - 1; i >= 0; i--)
                {
                    ProcessTree.TerminateVerified(alive[i]);
                }
                Thread.Sleep(80);
            }

            List<ProcessIdentity> remaining = ProcessTree.Capture(run.Pid, run.RootCreationTicks, run.Processes);
            if (remaining.Count > 0)
            {
                run.Processes = remaining;
                SaveStateLocked();
                string message = "Не удалось остановить все процессы программы (осталось: " + remaining.Count +
                    "). Возможно, часть из них запущена с правами администратора.";
                return new OperationResult(false, message, RuntimeInfo.FromError(message));
            }

            CloseRootHandleLocked(id);
            CloseJobHandleLocked(id);
            _runs.Remove(id);
            _lastErrors.Remove(id);
            SaveStateLocked();
            AppendLog(logPath, "\r\n=== Пульт: программа остановлена " + DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss") + " ===\r\n");
            return new OperationResult(true, "", RuntimeInfo.Stopped());
        }

        private RuntimeInfo FinishFinishedJobLocked(string id, RunRecord run, string logPath, bool reportError)
        {
            uint exitCode = 0;
            bool haveExitCode = false;
            IntPtr handle;
            if (_rootHandles.TryGetValue(id, out handle))
            {
                try
                {
                    if (NativeProcess.WaitForSingleObject(handle, 500) == NativeProcess.WAIT_OBJECT_0 &&
                        NativeProcess.GetExitCodeProcess(handle, out exitCode))
                    {
                        haveExitCode = true;
                    }
                }
                finally
                {
                    NativeProcess.CloseHandle(handle);
                    _rootHandles.Remove(id);
                }
            }
            _runs.Remove(id);
            CloseJobHandleLocked(id);
            SaveStateLocked();
            if (haveExitCode && exitCode != 0 && reportError)
            {
                string message = "Команда завершилась с кодом " + exitCode + ". Подробности — в журнале.";
                _lastErrors[id] = message;
                AppendLog(logPath, "\r\n[Пульт] " + message + "\r\n");
                return RuntimeInfo.FromError(message);
            }
            return RuntimeInfo.Stopped();
        }

        private OperationResult FailStart(string id, string message, string logPath)
        {
            _lastErrors[id] = message;
            AppendLog(logPath, "[Пульт] Ошибка запуска: " + message + "\r\n\r\n");
            return new OperationResult(false, message, RuntimeInfo.FromError(message));
        }

        private void SaveStateLocked()
        {
            try
            {
                PanelState state = new PanelState();
                foreach (KeyValuePair<string, RunRecord> pair in _runs)
                {
                    RunRecord copy = new RunRecord();
                    copy.JobName = pair.Value.JobName;
                    copy.Pid = pair.Value.Pid;
                    copy.StartedUtc = pair.Value.StartedUtc;
                    copy.RootCreationTicks = pair.Value.RootCreationTicks;
                    copy.Processes = new List<ProcessIdentity>();
                    if (pair.Value.Processes != null)
                    {
                        foreach (ProcessIdentity identity in pair.Value.Processes)
                        {
                            copy.Processes.Add(new ProcessIdentity(identity.Pid, identity.CreationTicks));
                        }
                    }
                    state.Runs[pair.Key] = copy;
                }
                _stateStore.Save(state);
            }
            catch
            {
                // Процесс уже запущен; проблема записи состояния не должна его завершать.
            }
        }

        private void CloseRootHandleLocked(string id)
        {
            IntPtr handle;
            if (_rootHandles.TryGetValue(id, out handle))
            {
                if (handle != IntPtr.Zero)
                {
                    NativeProcess.CloseHandle(handle);
                }
                _rootHandles.Remove(id);
            }
        }

        private void CloseJobHandleLocked(string id)
        {
            IntPtr handle;
            if (_jobHandles.TryGetValue(id, out handle))
            {
                if (handle != IntPtr.Zero)
                {
                    NativeProcess.CloseHandle(handle);
                }
                _jobHandles.Remove(id);
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException("ProcessManager");
            }
        }

        private static void RotateLog(string logPath)
        {
            if (!File.Exists(logPath))
            {
                return;
            }
            FileInfo info = new FileInfo(logPath);
            if (info.Length < MaxLogBytes)
            {
                return;
            }
            string old = logPath + ".old";
            try
            {
                if (File.Exists(old))
                {
                    File.Delete(old);
                }
                File.Move(logPath, old);
            }
            catch
            {
                // Если старый журнал занят, просто продолжаем писать в текущий.
            }
        }

        private static void AppendLog(string logPath, string text)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(logPath));
                File.AppendAllText(logPath, text, new UTF8Encoding(false));
            }
            catch
            {
                // Журнал — вспомогательный инструмент, его недоступность не должна ломать запуск.
            }
        }

        private static string ExpandPath(string path)
        {
            string value = (path ?? "").Trim();
            if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"')
            {
                value = value.Substring(1, value.Length - 2).Trim();
            }
            if (value.Length == 0)
            {
                return "";
            }
            try
            {
                return Environment.ExpandEnvironmentVariables(value);
            }
            catch
            {
                return value;
            }
        }

        private static string SafeFileStem(string id)
        {
            StringBuilder sb = new StringBuilder();
            if (!string.IsNullOrEmpty(id))
            {
                foreach (char c in id)
                {
                    if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_')
                    {
                        sb.Append(c);
                    }
                    else
                    {
                        sb.Append('_');
                    }
                }
            }
            if (sb.Length == 0)
            {
                sb.Append("program");
            }
            return sb.ToString();
        }

        private static string Win32Message(int code)
        {
            if (code == 0)
            {
                return "неизвестная ошибка Windows.";
            }
            return new Win32Exception(code).Message;
        }
    }
}
