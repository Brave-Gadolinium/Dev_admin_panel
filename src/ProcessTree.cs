using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Pult
{
    /// <summary>
    /// Резервный учёт дерева процессов на случай, если панель была закрыта:
    /// описатель Job Object при этом закрывается, но сами процессы продолжают работать.
    /// Снимок PID + времени создания позволяет новой копии панели снова найти процесс,
    /// показать его как запущенный и корректно остановить всё дерево.
    /// </summary>
    internal static class ProcessTree
    {
        private sealed class Entry
        {
            public int Pid;
            public int ParentPid;
        }

        private struct ParentRef
        {
            public int ParentPid;
            public long MinCreationTicks;
        }

        public static List<ProcessIdentity> Capture(int rootPid, long rootCreationTicks, List<ProcessIdentity> known)
        {
            List<ProcessIdentity> result = new List<ProcessIdentity>();
            Dictionary<int, Entry> all = new Dictionary<int, Entry>();
            Dictionary<int, List<int>> children = new Dictionary<int, List<int>>();
            IntPtr snapshot = NativeProcess.CreateToolhelp32Snapshot(NativeProcess.TH32CS_SNAPPROCESS, 0);
            if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1))
            {
                return result;
            }
            try
            {
                NativeProcess.PROCESSENTRY32 entry = new NativeProcess.PROCESSENTRY32();
                entry.dwSize = (uint)Marshal.SizeOf(typeof(NativeProcess.PROCESSENTRY32));
                if (NativeProcess.Process32First(snapshot, ref entry))
                {
                    do
                    {
                        Entry e = new Entry();
                        e.Pid = (int)entry.th32ProcessID;
                        e.ParentPid = (int)entry.th32ParentProcessID;
                        all[e.Pid] = e;
                        List<int> list;
                        if (!children.TryGetValue(e.ParentPid, out list))
                        {
                            list = new List<int>();
                            children[e.ParentPid] = list;
                        }
                        list.Add(e.Pid);
                    }
                    while (NativeProcess.Process32Next(snapshot, ref entry));
                }
            }
            finally
            {
                NativeProcess.CloseHandle(snapshot);
            }

            HashSet<int> resultPids = new HashSet<int>();
            HashSet<int> queuedParents = new HashSet<int>();
            Queue<ParentRef> queue = new Queue<ParentRef>();

            if (rootPid > 0)
            {
                if (!all.ContainsKey(rootPid))
                {
                    Enqueue(queue, queuedParents, rootPid, rootCreationTicks);
                }
                else
                {
                    long? ticks = GetCreationTicks(rootPid);
                    if (ticks.HasValue && ticks.Value == rootCreationTicks)
                    {
                        Add(result, resultPids, rootPid, ticks.Value);
                        Enqueue(queue, queuedParents, rootPid, ticks.Value);
                    }
                    // Если PID уже принадлежит другому процессу, не используем его как родителя.
                }
            }

            if (known != null)
            {
                foreach (ProcessIdentity identity in known)
                {
                    if (identity == null || identity.Pid <= 0) continue;
                    if (!all.ContainsKey(identity.Pid))
                    {
                        // Процесс уже завершился, но его дочерние процессы ещё могут работать.
                        // PID свободен, поэтому связь по ParentProcessId безопасна.
                        Enqueue(queue, queuedParents, identity.Pid, identity.CreationTicks);
                        continue;
                    }
                    long? ticks = GetCreationTicks(identity.Pid);
                    if (ticks.HasValue && ticks.Value == identity.CreationTicks)
                    {
                        Add(result, resultPids, identity.Pid, ticks.Value);
                        Enqueue(queue, queuedParents, identity.Pid, ticks.Value);
                    }
                }
            }

            while (queue.Count > 0)
            {
                ParentRef parent = queue.Dequeue();
                List<int> childPids;
                if (!children.TryGetValue(parent.ParentPid, out childPids))
                {
                    continue;
                }
                foreach (int pid in childPids)
                {
                    if (resultPids.Contains(pid)) continue;
                    long? ticks = GetCreationTicks(pid);
                    if (!ticks.HasValue) continue;
                    // Дочерний процесс не может быть создан раньше родителя.
                    // Это отсекает чужие процессы при повторном использовании PID.
                    if (ticks.Value < parent.MinCreationTicks) continue;
                    Add(result, resultPids, pid, ticks.Value);
                    Enqueue(queue, queuedParents, pid, ticks.Value);
                }
            }
            return result;
        }

        public static bool TerminateVerified(ProcessIdentity identity)
        {
            if (identity == null || identity.Pid <= 0) return false;
            IntPtr handle = NativeProcess.OpenProcess(NativeProcess.PROCESS_TERMINATE | NativeProcess.PROCESS_QUERY_LIMITED_INFORMATION, false, identity.Pid);
            if (handle == IntPtr.Zero)
            {
                return false;
            }
            try
            {
                long? ticks = GetCreationTicksFromHandle(handle);
                if (!ticks.HasValue || ticks.Value != identity.CreationTicks)
                {
                    return false;
                }
                return NativeProcess.TerminateProcess(handle, 1);
            }
            finally
            {
                NativeProcess.CloseHandle(handle);
            }
        }

        public static long? GetCreationTicks(int pid)
        {
            IntPtr handle = NativeProcess.OpenProcess(NativeProcess.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (handle == IntPtr.Zero)
            {
                return null;
            }
            try
            {
                return GetCreationTicksFromHandle(handle);
            }
            finally
            {
                NativeProcess.CloseHandle(handle);
            }
        }

        public static long? GetCreationTicksFromHandle(IntPtr handle)
        {
            long creation, exit, kernel, user;
            if (!NativeProcess.GetProcessTimes(handle, out creation, out exit, out kernel, out user))
            {
                return null;
            }
            try
            {
                return DateTime.FromFileTimeUtc(creation).Ticks;
            }
            catch
            {
                return null;
            }
        }

        public static bool SameList(List<ProcessIdentity> a, List<ProcessIdentity> b)
        {
            int countA = a == null ? 0 : a.Count;
            int countB = b == null ? 0 : b.Count;
            if (countA != countB) return false;
            for (int i = 0; i < countA; i++)
            {
                if (a[i].Pid != b[i].Pid || a[i].CreationTicks != b[i].CreationTicks) return false;
            }
            return true;
        }

        private static void Add(List<ProcessIdentity> result, HashSet<int> pids, int pid, long ticks)
        {
            if (!pids.Add(pid)) return;
            ProcessIdentity identity = new ProcessIdentity(pid, ticks);
            result.Add(identity);
        }

        private static void Enqueue(Queue<ParentRef> queue, HashSet<int> queued, int parentPid, long minTicks)
        {
            if (!queued.Add(parentPid)) return;
            ParentRef reference = new ParentRef();
            reference.ParentPid = parentPid;
            reference.MinCreationTicks = minTicks;
            queue.Enqueue(reference);
        }
    }
}
