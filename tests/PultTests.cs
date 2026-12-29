using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Pult;

namespace PultTests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;
        private static string _root;
        private static string _fixtures;
        private static string _python = "python";
        private static readonly List<string> _failures = new List<string>();

        private static int Main(string[] args)
        {
            try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
            _root = Path.Combine(Path.GetTempPath(), "PultTests-" + Guid.NewGuid().ToString("N"));
            _fixtures = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "fixtures"));
            if (!Directory.Exists(_fixtures))
            {
                string fromCwd = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "tests", "fixtures"));
                if (Directory.Exists(fromCwd)) _fixtures = fromCwd;
            }
            if (args.Length > 0)
            {
                _fixtures = Path.GetFullPath(args[0]);
            }
            string configuredPython = Environment.GetEnvironmentVariable("PULT_TEST_PYTHON");
            if (!string.IsNullOrEmpty(configuredPython))
            {
                _python = configuredPython;
            }
            Directory.CreateDirectory(_root);
            Console.WriteLine("Pult test suite");
            Console.WriteLine("Root: " + _root);
            Console.WriteLine("Fixtures: " + _fixtures);
            Console.WriteLine("Python: " + _python);
            Console.WriteLine();

            Run("Config: JSON round-trip keeps Cyrillic and special characters", TestConfigRoundTrip);
            Run("Config: corrupt JSON produces backup and warning", TestCorruptConfig);
            Run("Config: URL and accent normalization", TestUrlAndAccentNormalization);
            Run("Git: absent, present with branch, and missing folder", TestGitChecker);
            Run("Process: start -> close host -> process keeps running -> reattach -> stop", TestProcessIndependenceAndReattach);
            Run("Process: stop terminates the whole child tree", TestProcessTree);
            Run("Process: stopping one program does not affect another", TestTwoProgramsIsolation);
            Run("Process: unknown command reports an error and is logged", TestBadCommand);
            Run("Process: non-zero exit becomes an error; zero exit becomes stopped", TestExitCodes);
            Run("Process: repeated start is rejected without spawning a duplicate", TestDuplicateStart);
            Run("Process: missing folder is rejected", TestMissingFolder);
            Run("Web: foreign local listener is detected on IPv4 and IPv6", TestWebForeignEndpoint);
            Run("Web: own listener is recognized, other card is reported as foreign", TestWebOwnEndpoint);
            Run("Network: external and service connections are shown before local ephemeral ones", TestNetworkDisplayOrder);

            Console.WriteLine();
            Console.WriteLine("RESULT: passed=" + _passed + " failed=" + _failed);
            if (_failed > 0)
            {
                Console.WriteLine("FAILED TESTS:");
                foreach (string failure in _failures) Console.WriteLine("  - " + failure);
            }
            try
            {
                if (Directory.Exists(_root)) Directory.Delete(_root, true);
            }
            catch
            {
            }
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                test();
                sw.Stop();
                _passed++;
                Console.WriteLine("PASS  " + name + "  (" + sw.ElapsedMilliseconds + " ms)");
            }
            catch (Exception ex)
            {
                sw.Stop();
                _failed++;
                _failures.Add(name + ": " + ex.Message);
                Console.WriteLine("FAIL  " + name + "  (" + sw.ElapsedMilliseconds + " ms)");
                Console.WriteLine("      " + ex.Message.Replace("\r", "").Replace("\n", "\n      "));
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void Equal(string expected, string actual, string what)
        {
            if (!string.Equals(expected, actual, StringComparison.Ordinal))
            {
                throw new Exception(what + ": expected [" + expected + "], got [" + actual + "]");
            }
        }

        private static string NewDir(string name)
        {
            string dir = Path.Combine(_root, name);
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void TestConfigRoundTrip()
        {
            string data = NewDir("config-roundtrip");
            ConfigStore store = new ConfigStore(data);
            PanelConfig config = new PanelConfig();
            ProgramProfile p = new ProgramProfile();
            p.Id = "profile-\"1\"";
            p.Name = "Печать «Честный ЗНАК» \\ тест";
            p.Folder = @"D:\Проекты\Печать с пробелами";
            p.Command = "python \"app.py\" --name \"Тест\"";
            p.WorkingDirectory = "";
            p.WebUrl = "localhost:5000/печать";
            p.Accent = "#0D9488";
            config.Programs.Add(p);
            store.Save(config);
            string raw = File.ReadAllText(store.ConfigPath, Encoding.UTF8);
            Assert(raw.Contains("Печать «Честный ЗНАК»"), "config.json should contain readable Cyrillic text");
            Assert(raw.Contains("schemaVersion"), "config.json should contain schemaVersion");
            PanelConfig loaded = store.Load();
            Assert(store.LastWarning == "", "valid config should not produce a warning");
            Assert(loaded.Programs.Count == 1, "one profile expected");
            ProgramProfile q = loaded.Programs[0];
            Equal(p.Id, q.Id, "id");
            Equal(p.Name, q.Name, "name");
            Equal(p.Folder, q.Folder, "folder");
            Equal(p.Command, q.Command, "command");
            Equal(p.Accent, q.Accent, "accent");
            Assert(q.WebUrl.StartsWith("http://localhost:5000/", StringComparison.Ordinal), "URL should be normalized with http://");
            Assert(!File.Exists(store.ConfigPath + ".tmp") && Directory.GetFiles(data, "*.tmp-*").Length == 0, "temporary files should be cleaned up");
        }

        private static void TestCorruptConfig()
        {
            string data = NewDir("config-corrupt");
            ConfigStore store = new ConfigStore(data);
            Directory.CreateDirectory(data);
            File.WriteAllText(store.ConfigPath, "{ this is not valid json", new UTF8Encoding(false));
            PanelConfig loaded = store.Load();
            Assert(loaded.Programs.Count == 0, "corrupt config should load as empty");
            Assert(!string.IsNullOrEmpty(store.LastWarning), "corrupt config should produce warning");
            string[] backups = Directory.GetFiles(data, "config.corrupt-*.json");
            Assert(backups.Length == 1, "one backup of corrupt config expected");
            Assert(File.ReadAllText(backups[0]).Contains("this is not valid json"), "backup should preserve original content");
        }

        private static void TestUrlAndAccentNormalization()
        {
            Equal("", UrlHelper.NormalizeWebUrl("   "), "blank URL");
            Equal("http://localhost:5000/", UrlHelper.NormalizeWebUrl("localhost:5000"), "URL without scheme");
            Equal("https://example.test/app?q=1", UrlHelper.NormalizeWebUrl(" https://example.test/app?q=1 "), "https URL");
            Assert(UrlHelper.NormalizeWebUrl("ftp://example.test") == null, "ftp must be rejected");
            Assert(UrlHelper.NormalizeWebUrl("javascript:alert(1)") == null, "javascript scheme must be rejected");
            Assert(UrlHelper.NormalizeWebUrl("http://") == null, "missing host must be rejected");
            PanelConfig config = new PanelConfig();
            ProgramProfile p = new ProgramProfile();
            p.Name = "X";
            p.WebUrl = "ftp://bad";
            p.Accent = "not-a-color";
            config.Programs.Add(p);
            ConfigStore.Normalize(config);
            Equal("", p.WebUrl, "invalid URL should be cleared during normalization");
            Equal(UrlHelper.DefaultAccents[0], p.Accent, "invalid accent should be replaced");
            Assert(p.Id.Length > 0, "missing id should be generated");
        }

        private static void TestGitChecker()
        {
            GitInfo missing = GitChecker.Check(Path.Combine(_root, "git-missing"));
            Assert(missing.Presence == GitPresence.MissingFolder, "nonexistent folder should be MissingFolder");
            string plain = NewDir("git-plain");
            GitInfo none = GitChecker.Check(plain);
            Assert(none.Presence == GitPresence.NotRepository, "plain folder should be NotRepository, got " + none.Presence);
            string repo = NewDir("Git Проект с пробелами");
            int code = RunGit(repo, "init -q -b main");
            if (code != 0)
            {
                code = RunGit(repo, "init -q");
                if (code != 0) throw new Exception("git init failed with code " + code);
            }
            GitInfo found = GitChecker.Check(repo);
            Assert(found.Presence == GitPresence.Repository, "initialized folder should be Repository, got " + found.Presence + " / " + found.Detail);
            Assert(found.Branch == "main" || found.Branch == "master", "unexpected branch: [" + found.Branch + "]");
            Assert(Directory.Exists(Path.Combine(repo, ".git")), ".git directory should exist");
            GitInfo quoted = GitChecker.Check("\"" + repo + "\"");
            Assert(quoted.Presence == GitPresence.Repository, "quoted path should also be recognized");
        }

        private static int RunGit(string cwd, string arguments)
        {
            ProcessStartInfo start = new ProcessStartInfo();
            start.FileName = "git";
            start.Arguments = arguments;
            start.WorkingDirectory = cwd;
            start.UseShellExecute = false;
            start.CreateNoWindow = true;
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;
            using (Process p = Process.Start(start))
            {
                p.StandardOutput.ReadToEnd();
                p.StandardError.ReadToEnd();
                p.WaitForExit(5000);
                return p.ExitCode;
            }
        }

        private static string Quote(string path)
        {
            return "\"" + path + "\"";
        }

        private static string WorkerCommand(string modeAndArgs)
        {
            string worker = Path.Combine(_fixtures, "worker.py");
            return Quote(_python) + " " + Quote(worker) + " " + modeAndArgs;
        }

        private static ProgramProfile MakeWorkerProfile(string id, string projectDir, string command)
        {
            ProgramProfile p = new ProgramProfile();
            p.Id = id;
            p.Name = "Test " + id;
            p.Folder = projectDir;
            p.Command = command;
            p.WorkingDirectory = "";
            p.WebUrl = "";
            p.Accent = UrlHelper.DefaultAccents[0];
            return p;
        }

        private static bool WaitFor(Func<bool> condition, int timeoutMs)
        {
            DateTime end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < end)
            {
                if (condition()) return true;
                Thread.Sleep(40);
            }
            return condition();
        }

        private static string[] ReadHeartbeat(string path)
        {
            if (!File.Exists(path)) return new string[0];
            try
            {
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader reader = new StreamReader(stream, Encoding.ASCII))
                {
                    return reader.ReadToEnd().Trim().Split('|');
                }
            }
            catch
            {
                return new string[0];
            }
        }

        private static long HeartbeatTimestamp(string path)
        {
            string[] parts = ReadHeartbeat(path);
            if (parts.Length < 3) throw new Exception("heartbeat file is incomplete: " + path);
            return long.Parse(parts[1], CultureInfo.InvariantCulture);
        }

        private static bool ProcessAlive(int pid)
        {
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    return !p.HasExited;
                }
            }
            catch
            {
                return false;
            }
        }

        private static string LogText(ProcessManager manager, string id)
        {
            string path = manager.GetLogPath(id);
            if (!File.Exists(path)) return "";
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }

        private static int CountOccurrences(string text, string item)
        {
            int count = 0;
            int index = 0;
            while ((index = text.IndexOf(item, index, StringComparison.Ordinal)) >= 0)
            {
                count++;
                index += item.Length;
            }
            return count;
        }

        private static void TestProcessIndependenceAndReattach()
        {
            string data = NewDir("proc-independence-data");
            string project = NewDir("proc-independence-project");
            ProgramProfile profile = MakeWorkerProfile("long-1", project, WorkerCommand("long heartbeat.txt first"));
            string heartbeat = Path.Combine(project, "heartbeat.txt");
            ProcessManager first = new ProcessManager(data);
            OperationResult started;
            try
            {
                started = first.Start(profile);
                Assert(started.Success, "start should succeed: " + started.Message);
                Assert(started.Info.State == RunState.Running, "process should be Running after start");
                Assert(started.Info.Pid > 0, "pid expected");
                Assert(WaitFor(delegate { return File.Exists(heartbeat); }, 3000), "worker heartbeat did not appear");
                string log = LogText(first, profile.Id);
                Assert(log.Contains("worker started: first"), "stdout should be written to the log file directly, got: " + log);
                Assert(log.Contains("stderr check: first"), "stderr should be written to the log file directly");
                int childPid = int.Parse(ReadHeartbeat(heartbeat)[0], CultureInfo.InvariantCulture);
                first.GetStatus(profile.Id);
                first.GetStatus(profile.Id);
                first.GetStatus(profile.Id);
                string stateAfterPolls = File.ReadAllText(Path.Combine(data, "state.json"), Encoding.UTF8);
                int pidEntries = CountOccurrences(stateAfterPolls, "{ \"pid\": " + started.Info.Pid + ", \"creationTicks\"");
                Assert(pidEntries == 1, "process snapshot must contain each PID exactly once, found " + pidEntries);
                long before = HeartbeatTimestamp(heartbeat);
                first.Dispose(); // это эквивалент закрытия панели
                Assert(WaitFor(delegate { return HeartbeatTimestamp(heartbeat) > before; }, 2500),
                    "worker must keep running after the control host exits; alive=" + ProcessAlive(childPid) +
                    " heartbeat=[" + string.Join("|", ReadHeartbeat(heartbeat)) + "]");
                Assert(ProcessAlive(childPid), "worker process must stay alive after the control host exits");
                Assert(File.Exists(Path.Combine(data, "state.json")), "state.json should persist the run before exit");

                ProcessManager second = new ProcessManager(data);
                try
                {
                    RuntimeInfo reattached = second.GetStatus(profile.Id);
                    Assert(reattached.State == RunState.Running, "a new panel instance should reattach to the running job, got " + reattached.State + " " + reattached.Error);
                    Assert(reattached.Pid == started.Info.Pid, "reattached PID should match");
                    second.Dispose();
                }
                catch
                {
                    second.Dispose();
                    throw;
                }

                ProcessManager third = new ProcessManager(data);
                try
                {
                    long beforeStop = HeartbeatTimestamp(heartbeat);
                    OperationResult stop = third.Stop(profile.Id);
                    Assert(stop.Success, "stop should succeed: " + stop.Message);
                    Assert(stop.Info.State == RunState.Stopped, "stop should return Stopped");
                    Assert(third.GetStatus(profile.Id).State == RunState.Stopped, "status after stop should be Stopped");
                    Thread.Sleep(250);
                    Assert(!ProcessAlive(childPid), "worker process should be terminated by stop");
                    long afterStop = HeartbeatTimestamp(heartbeat);
                    Thread.Sleep(220);
                    long afterStop2 = HeartbeatTimestamp(heartbeat);
                    Assert(afterStop2 == afterStop, "heartbeat must not advance after stop (was " + beforeStop + ", now " + afterStop + "/" + afterStop2 + ")");
                    string stopLog = LogText(third, profile.Id);
                    Assert(stopLog.Contains("программа остановлена"), "log should contain stop marker");
                }
                finally
                {
                    third.Dispose();
                }
            }
            finally
            {
                // If an assertion failed while running, make one more cleanup attempt.
                try
                {
                    ProcessManager cleanup = new ProcessManager(data);
                    cleanup.Stop(profile.Id);
                    cleanup.Dispose();
                }
                catch
                {
                }
            }
        }

        private static void TestProcessTree()
        {
            string data = NewDir("proc-tree-data");
            string project = NewDir("proc-tree-project");
            ProgramProfile profile = MakeWorkerProfile("tree-1", project, WorkerCommand("tree parent.txt child.txt"));
            ProcessManager manager = new ProcessManager(data);
            int parentPid = 0;
            int childPid = 0;
            try
            {
                OperationResult started = manager.Start(profile);
                Assert(started.Success, "tree start failed: " + started.Message);
                string parent = Path.Combine(project, "parent.txt");
                string child = Path.Combine(project, "child.txt");
                Assert(WaitFor(delegate { return File.Exists(parent) && File.Exists(child); }, 5000), "parent and child heartbeats did not appear");
                parentPid = int.Parse(ReadHeartbeat(parent)[0], CultureInfo.InvariantCulture);
                childPid = int.Parse(ReadHeartbeat(child)[0], CultureInfo.InvariantCulture);
                Assert(parentPid != childPid, "parent and child PIDs should differ");
                Assert(ProcessAlive(parentPid) && ProcessAlive(childPid), "both processes should be alive before stop");
                RuntimeInfo status = manager.GetStatus(profile.Id);
                Assert(status.State == RunState.Running, "job should be running with multiple processes");
                OperationResult stop = manager.Stop(profile.Id);
                Assert(stop.Success, "tree stop failed: " + stop.Message);
                Thread.Sleep(200);
                Assert(!ProcessAlive(parentPid), "parent should be terminated");
                Assert(!ProcessAlive(childPid), "grandchild/child should be terminated by Job Object");
            }
            finally
            {
                try { manager.Stop(profile.Id); } catch { }
                manager.Dispose();
            }
        }

        private static void TestTwoProgramsIsolation()
        {
            string data = NewDir("proc-two-data");
            string project = NewDir("proc-two-project");
            ProgramProfile a = MakeWorkerProfile("two-a", project, WorkerCommand("long a.txt A"));
            ProgramProfile b = MakeWorkerProfile("two-b", project, WorkerCommand("long b.txt B"));
            ProcessManager manager = new ProcessManager(data);
            try
            {
                OperationResult ra = manager.Start(a);
                OperationResult rb = manager.Start(b);
                Assert(ra.Success && rb.Success, "both programs should start");
                string ha = Path.Combine(project, "a.txt");
                string hb = Path.Combine(project, "b.txt");
                Assert(WaitFor(delegate { return File.Exists(ha) && File.Exists(hb); }, 4000), "both heartbeats should appear");
                int pidA = int.Parse(ReadHeartbeat(ha)[0], CultureInfo.InvariantCulture);
                int pidB = int.Parse(ReadHeartbeat(hb)[0], CultureInfo.InvariantCulture);
                OperationResult stopA = manager.Stop(a.Id);
                Assert(stopA.Success, "stopping A should succeed");
                Thread.Sleep(180);
                Assert(!ProcessAlive(pidA), "A should be stopped");
                Assert(ProcessAlive(pidB), "B must still be running");
                long bBefore = HeartbeatTimestamp(hb);
                Assert(WaitFor(delegate { return HeartbeatTimestamp(hb) > bBefore; }, 2000),
                    "B heartbeat should keep advancing after A was stopped");
                Assert(manager.GetStatus(b.Id).State == RunState.Running, "B status should be Running");
                manager.Stop(b.Id);
                Thread.Sleep(180);
                Assert(!ProcessAlive(pidB), "B should be stopped at the end");
            }
            finally
            {
                try { manager.Stop(a.Id); manager.Stop(b.Id); } catch { }
                manager.Dispose();
            }
        }

        private static void TestBadCommand()
        {
            string data = NewDir("proc-bad-data");
            string project = NewDir("proc-bad-project");
            ProgramProfile p = MakeWorkerProfile("bad-1", project, "pult_command_that_does_not_exist_94721");
            ProcessManager manager = new ProcessManager(data);
            try
            {
                OperationResult result = manager.Start(p);
                Assert(!result.Success, "missing command should fail");
                Assert(result.Info.State == RunState.Error, "missing command should be Error, got " + result.Info.State);
                Assert(result.Message.Length > 0, "error message should not be empty");
                RuntimeInfo status = manager.GetStatus(p.Id);
                Assert(status.State == RunState.Error, "status should retain the error until acknowledged");
                string log = LogText(manager, p.Id);
                Assert(log.Contains("Ошибка запуска") || log.Contains("завершилась с кодом"),
                    "log should contain the start error: " + log);
                OperationResult cleared = manager.Stop(p.Id);
                Assert(cleared.Success, "acknowledging an error should succeed");
                Assert(manager.GetStatus(p.Id).State == RunState.Stopped, "status should become Stopped after acknowledgement");
            }
            finally
            {
                manager.Dispose();
            }
        }

        private static void TestExitCodes()
        {
            string data = NewDir("proc-exit-data");
            string project = NewDir("proc-exit-project");
            ProcessManager manager = new ProcessManager(data);
            try
            {
                ProgramProfile fail = MakeWorkerProfile("exit-7", project, WorkerCommand("fail"));
                OperationResult rf = manager.Start(fail);
                if (rf.Info.State == RunState.Running)
                {
                    Assert(WaitFor(delegate { return manager.GetStatus(fail.Id).State != RunState.Running; }, 4000), "failing command should finish");
                    rf = new OperationResult(false, manager.GetStatus(fail.Id).Error, manager.GetStatus(fail.Id));
                }
                Assert(rf.Info.State == RunState.Error, "exit code 7 should produce Error, got " + rf.Info.State);
                Assert(rf.Info.Error.Contains("7"), "error should mention exit code 7: " + rf.Info.Error);
                string stateJson = File.Exists(Path.Combine(data, "state.json")) ? File.ReadAllText(Path.Combine(data, "state.json")) : "";
                Assert(!stateJson.Contains("exit-7"), "finished failing job should be removed from state.json");
                manager.Stop(fail.Id);

                ProgramProfile once = MakeWorkerProfile("exit-0", project, WorkerCommand("once"));
                OperationResult ro = manager.Start(once);
                Assert(ro.Success, "one-shot command should not be reported as error: " + ro.Message);
                if (ro.Info.State == RunState.Running)
                {
                    Assert(WaitFor(delegate { return manager.GetStatus(once.Id).State != RunState.Running; }, 4000), "one-shot command should finish");
                }
                RuntimeInfo after = manager.GetStatus(once.Id);
                Assert(after.State == RunState.Stopped, "exit code 0 should become Stopped, got " + after.State + " " + after.Error);
                string log = LogText(manager, once.Id);
                Assert(log.Contains("one-shot completed"), "one-shot output should be logged");
            }
            finally
            {
                manager.Dispose();
            }
        }

        private static void TestDuplicateStart()
        {
            string data = NewDir("proc-dup-data");
            string project = NewDir("proc-dup-project");
            ProgramProfile p = MakeWorkerProfile("dup-1", project, WorkerCommand("long dup.txt main"));
            ProcessManager manager = new ProcessManager(data);
            try
            {
                OperationResult first = manager.Start(p);
                Assert(first.Success, "first start should succeed");
                OperationResult second = manager.Start(p);
                Assert(!second.Success, "second start must be rejected while the first is running");
                Assert(second.Info.State == RunState.Running, "duplicate start should report Running");
                Assert(second.Message.Contains("уже запущена"), "duplicate start message should explain why: " + second.Message);
                Thread.Sleep(200);
                int hbPid = int.Parse(ReadHeartbeat(Path.Combine(project, "dup.txt"))[0], CultureInfo.InvariantCulture);
                Assert(ProcessAlive(hbPid), "original worker should still be alive");
                manager.Stop(p.Id);
            }
            finally
            {
                try { manager.Stop(p.Id); } catch { }
                manager.Dispose();
            }
        }

        private static void TestMissingFolder()
        {
            string data = NewDir("proc-missing-data");
            ProgramProfile p = MakeWorkerProfile("missing-1", Path.Combine(_root, "no-such-folder"), WorkerCommand("long x.txt"));
            ProcessManager manager = new ProcessManager(data);
            try
            {
                OperationResult result = manager.Start(p);
                Assert(!result.Success, "missing folder should fail");
                Assert(result.Info.State == RunState.Error, "missing folder should be Error");
                Assert(result.Message.Contains("не найдена"), "error should mention missing folder: " + result.Message);
            }
            finally
            {
                manager.Dispose();
            }
        }

        private static int ReserveFreePort(bool ipv6)
        {
            TcpListener probe = new TcpListener(ipv6 ? IPAddress.IPv6Loopback : IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }

        private static string ListenerCommand(string host, int port)
        {
            string listener = Path.Combine(_fixtures, "listener.py");
            return Quote(_python) + " " + Quote(listener) + " " + host + " " +
                port.ToString(CultureInfo.InvariantCulture);
        }

        private static void TestWebForeignEndpoint()
        {
            string data = NewDir("web-foreign-data");
            ProcessManager manager = new ProcessManager(data);
            try
            {
                foreach (bool ipv6 in new bool[] { false, true })
                {
                    if (ipv6 && !Socket.OSSupportsIPv6) continue;
                    TcpListener foreign = new TcpListener(ipv6 ? IPAddress.IPv6Loopback : IPAddress.Loopback, 0);
                    foreign.Start();
                    try
                    {
                        int port = ((IPEndPoint)foreign.LocalEndpoint).Port;
                        int currentPid = Process.GetCurrentProcess().Id;
                        List<int> pids = TcpPortInspector.GetListeningProcessIds(port);
                        Assert(pids.Contains(currentPid),
                            "port " + port + " should belong to test process " + currentPid + ", got [" +
                            string.Join(",", pids.ToArray()) + "]");
                        WebEndpointInfo info = manager.InspectWebEndpoint("web-foreign", port);
                        Assert(info.State == WebEndpointState.Foreign,
                            "listener of test process must be Foreign, got " + info.State + " for port " + port);
                        Assert(info.OwnerPids.Contains(currentPid), "foreign listener PID should be reported");
                        Assert(info.OwnerPids.Count > 0 && info.OwnerNames.Count == info.OwnerPids.Count,
                            "each listener PID should have a diagnostic name");
                        Assert(info.OtherProgramId.Length == 0, "unmanaged listener should not be attributed to a card");
                    }
                    finally
                    {
                        foreign.Stop();
                    }
                }
            }
            finally
            {
                manager.Dispose();
            }
        }

        private static void TestWebOwnEndpoint()
        {
            string data = NewDir("web-own-data");
            string project = NewDir("web-own-project");
            ProcessManager manager = new ProcessManager(data);
            int ipv4Port = ReserveFreePort(false);
            int ipv6Port = Socket.OSSupportsIPv6 ? ReserveFreePort(true) : 0;
            ProgramProfile own = MakeWorkerProfile("web-own", project, ListenerCommand("127.0.0.1", ipv4Port));
            ProgramProfile other = null;
            try
            {
                OperationResult started = manager.Start(own);
                Assert(started.Success, "own listener should start: " + started.Message);
                WebEndpointInfo ownInfo = null;
                Assert(WaitFor(delegate
                {
                    ownInfo = manager.InspectWebEndpoint(own.Id, ipv4Port);
                    return ownInfo.State == WebEndpointState.Own;
                }, 6000), "listener started by this card must be Own, got " + ownInfo.State + " " + LogText(manager, own.Id));
                Assert(ownInfo.OwnerNames.Count > 0 && ownInfo.OwnerNames[0].IndexOf("python", StringComparison.OrdinalIgnoreCase) >= 0,
                    "own listener should be identified as python: " + string.Join(", ", ownInfo.OwnerNames.ToArray()));

                if (ipv6Port > 0)
                {
                    other = MakeWorkerProfile("web-other-ipv6", project, ListenerCommand("::1", ipv6Port));
                    OperationResult second = manager.Start(other);
                    Assert(second.Success, "IPv6 listener should start: " + second.Message);
                    WebEndpointInfo otherInfo = null;
                    Assert(WaitFor(delegate
                    {
                        otherInfo = manager.InspectWebEndpoint(other.Id, ipv6Port);
                        return otherInfo.State == WebEndpointState.Own;
                    }, 6000), "IPv6 listener started by second card must be Own, got " + otherInfo.State + " " + LogText(manager, other.Id));

                    WebEndpointInfo cross = manager.InspectWebEndpoint(own.Id, ipv6Port);
                    Assert(cross.State == WebEndpointState.Foreign, "port of another card must be Foreign, got " + cross.State);
                    Assert(string.Equals(cross.OtherProgramId, other.Id, StringComparison.OrdinalIgnoreCase),
                        "foreign port should be attributed to the second card, got [" + cross.OtherProgramId + "]");
                }
            }
            finally
            {
                try { manager.Stop(own.Id); } catch { }
                if (other != null)
                {
                    try { manager.Stop(other.Id); } catch { }
                }
                manager.Dispose();
            }
            Assert(WaitFor(delegate { return new ProcessManager(data).InspectWebEndpoint(own.Id, ipv4Port).State != WebEndpointState.Own; }, 3000),
                "stopped card must not own its old port");
        }

        private static NetworkSocketInfo TestSocket(string remoteAddress, int remotePort, bool inbound)
        {
            NetworkSocketInfo socket = new NetworkSocketInfo();
            socket.RemoteAddress = remoteAddress;
            socket.RemotePort = remotePort;
            socket.Inbound = inbound;
            socket.State = 5;
            return socket;
        }

        private static void TestNetworkDisplayOrder()
        {
            NetworkSocketInfo telegram = TestSocket("149.154.167.220", 443, false);
            NetworkSocketInfo mysql = TestSocket("127.0.0.1", 3306, false);
            NetworkSocketInfo localEphemeral = TestSocket("127.0.0.1", 49459, false);
            NetworkSocketInfo localIPv6 = TestSocket("::1", 3306, false);
            NetworkSocketInfo externalInbound = TestSocket("203.0.113.7", 51515, true);
            NetworkSocketInfo localInbound = TestSocket("127.0.0.1", 5057, true);
            List<NetworkSocketInfo> sockets = new List<NetworkSocketInfo>();
            sockets.AddRange(new NetworkSocketInfo[] { localInbound, localEphemeral, mysql, externalInbound, telegram, localIPv6 });
            sockets.Sort(NetworkSocketInfo.CompareForDisplay);

            Assert(ReferenceEquals(sockets[0], telegram),
                "primary outbound connection should be the external HTTPS endpoint, got " + sockets[0].RemoteEndpoint);
            Assert(ReferenceEquals(sockets[1], mysql) && ReferenceEquals(sockets[2], localIPv6),
                "local service endpoints should follow external ones and precede ephemeral connections");
            Assert(ReferenceEquals(sockets[3], localEphemeral),
                "ephemeral local connection should be the last outbound one");
            Assert(ReferenceEquals(sockets[4], externalInbound) && ReferenceEquals(sockets[5], localInbound),
                "inbound connections should follow outbound ones and prefer non-loopback clients");

            sockets.Reverse();
            sockets.Sort(NetworkSocketInfo.CompareForDisplay);
            Assert(ReferenceEquals(sockets[0], telegram) && ReferenceEquals(sockets[5], localInbound),
                "display ordering must not depend on the original table row order");
            Assert(NetworkSocketInfo.CompareForDisplay(null, null) == 0 &&
                NetworkSocketInfo.CompareForDisplay(null, telegram) > 0 &&
                NetworkSocketInfo.CompareForDisplay(telegram, null) < 0,
                "null sockets must sort last without throwing");
        }
    }
}
