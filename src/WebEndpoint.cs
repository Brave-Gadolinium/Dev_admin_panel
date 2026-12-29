using System;
using System.Collections.Generic;
using System.Net;
using System.Runtime.InteropServices;

namespace Pult
{
    public enum WebEndpointState
    {
        NotListening,
        Own,
        Foreign
    }

    /// <summary>
    /// Результат проверки локального порта перед открытием веб-интерфейса.
    /// Own — порт слушает процесс из дерева этой карточки; Foreign — чужая программа.
    /// </summary>
    public sealed class WebEndpointInfo
    {
        public WebEndpointState State { get; set; }
        public int Port { get; set; }
        public List<int> OwnerPids { get; set; }
        public List<string> OwnerNames { get; set; }
        public string OtherProgramId { get; set; }

        public WebEndpointInfo()
        {
            State = WebEndpointState.NotListening;
            Port = 0;
            OwnerPids = new List<int>();
            OwnerNames = new List<string>();
            OtherProgramId = "";
        }
    }

    /// <summary>
    /// Определяет PID процессов, слушающих TCP-порт, через таблицу владельцев
    /// iphlpapi.dll (IPv4 и IPv6). Проверка только читает системные таблицы.
    /// </summary>
    internal static class TcpPortInspector
    {
        private const int AF_INET = 2;
        private const int AF_INET6 = 23;
        private const int TCP_TABLE_OWNER_PID_LISTENER = 3;
        private const int TCP_TABLE_OWNER_PID_ALL = 5;
        private const uint ERROR_INSUFFICIENT_BUFFER = 122;
        private const uint NO_ERROR = 0;
        private const uint MIB_TCP_STATE_LISTEN = 2;

        [DllImport("iphlpapi.dll", SetLastError = true)]
        private static extern uint GetExtendedTcpTable(IntPtr pTcpTable, ref int pdwSize, bool bOrder,
            int ulAf, int tableClass, uint reserved);

        public static List<int> GetListeningProcessIds(int port)
        {
            HashSet<int> pids = new HashSet<int>();
            if (port <= 0 || port > 65535)
            {
                return new List<int>();
            }
            // MIB_TCPROW_OWNER_PID: dwState(0), dwLocalAddr(4), dwLocalPort(8),
            // dwRemoteAddr(12), dwRemotePort(16), dwOwningPid(20); размер 24 байта.
            AppendFamily(AF_INET, 24, 8, 0, 20, port, pids);
            // MIB_TCP6ROW_OWNER_PID: ucLocalAddr[16], dwLocalScopeId(16),
            // dwLocalPort(20), ucRemoteAddr[16], dwRemoteScopeId(40), dwRemotePort(44),
            // dwState(48), dwOwningPid(52); размер 56 байт.
            AppendFamily(AF_INET6, 56, 20, 48, 52, port, pids);
            List<int> result = new List<int>(pids);
            result.Sort();
            return result;
        }

        /// <summary>
        /// Возвращает снимок всех TCP-сокетов IPv4/IPv6 с PID владельца.
        /// Таблица только читается; методы не изменяют соединения и процессы.
        /// </summary>
        public static List<NetworkSocketInfo> GetAllConnections()
        {
            List<NetworkSocketInfo> result = new List<NetworkSocketInfo>();
            AppendAllFamily(AF_INET, result);
            AppendAllFamily(AF_INET6, result);
            return result;
        }

        private static void AppendAllFamily(int addressFamily, List<NetworkSocketInfo> result)
        {
            bool ipv6 = addressFamily == AF_INET6;
            int rowSize = ipv6 ? 56 : 24;
            int size = 0;
            uint status = GetExtendedTcpTable(IntPtr.Zero, ref size, false, addressFamily,
                TCP_TABLE_OWNER_PID_ALL, 0);
            if (status != ERROR_INSUFFICIENT_BUFFER && status != NO_ERROR)
            {
                // Например, IPv6 может быть отключён в системе.
                return;
            }
            if (size < 4)
            {
                size = 4096;
            }
            for (int attempt = 0; attempt < 3; attempt++)
            {
                IntPtr buffer = Marshal.AllocHGlobal(size);
                try
                {
                    int bufferSize = size;
                    status = GetExtendedTcpTable(buffer, ref bufferSize, false, addressFamily,
                        TCP_TABLE_OWNER_PID_ALL, 0);
                    if (status == ERROR_INSUFFICIENT_BUFFER)
                    {
                        size = bufferSize + 16;
                        continue;
                    }
                    if (status != NO_ERROR)
                    {
                        return;
                    }
                    int count = Marshal.ReadInt32(buffer);
                    int maxRows = (bufferSize - 4) / rowSize;
                    if (count < 0 || count > maxRows)
                    {
                        count = Math.Max(0, maxRows);
                    }
                    for (int i = 0; i < count; i++)
                    {
                        IntPtr row = IntPtr.Add(buffer, 4 + i * rowSize);
                        int pid = Marshal.ReadInt32(row, ipv6 ? 52 : 20);
                        if (pid <= 0)
                        {
                            continue;
                        }
                        NetworkSocketInfo socket = new NetworkSocketInfo();
                        socket.Protocol = "TCP";
                        socket.IsIPv6 = ipv6;
                        socket.Pid = pid;
                        if (ipv6)
                        {
                            socket.LocalAddress = ReadAddress(row, 0, 16, true);
                            socket.LocalPort = ConvertPort((uint)Marshal.ReadInt32(row, 20));
                            socket.RemoteAddress = ReadAddress(row, 24, 16, true);
                            socket.RemotePort = ConvertPort((uint)Marshal.ReadInt32(row, 44));
                            socket.State = Marshal.ReadInt32(row, 48);
                        }
                        else
                        {
                            socket.LocalAddress = ReadAddress(row, 4, 4, false);
                            socket.LocalPort = ConvertPort((uint)Marshal.ReadInt32(row, 8));
                            socket.RemoteAddress = ReadAddress(row, 12, 4, false);
                            socket.RemotePort = ConvertPort((uint)Marshal.ReadInt32(row, 16));
                            socket.State = Marshal.ReadInt32(row, 0);
                        }
                        socket.StateName = NetworkSocketInfo.GetStateName(socket.State);
                        result.Add(socket);
                    }
                    return;
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
        }

        private static string ReadAddress(IntPtr row, int offset, int length, bool ipv6)
        {
            byte[] bytes = new byte[length];
            for (int i = 0; i < length; i++)
            {
                bytes[i] = Marshal.ReadByte(row, offset + i);
            }
            IPAddress address = new IPAddress(bytes);
            if (ipv6 && address.IsIPv4MappedToIPv6)
            {
                address = address.MapToIPv4();
            }
            return address.ToString();
        }

        private static void AppendFamily(int addressFamily, int rowSize, int portOffset, int stateOffset,
            int pidOffset, int port, HashSet<int> result)
        {
            int size = 0;
            uint status = GetExtendedTcpTable(IntPtr.Zero, ref size, false, addressFamily,
                TCP_TABLE_OWNER_PID_LISTENER, 0);
            if (status != ERROR_INSUFFICIENT_BUFFER && status != NO_ERROR)
            {
                // Например, IPv6 может быть отключён в системе.
                return;
            }
            if (size < 4)
            {
                size = 4096;
            }
            for (int attempt = 0; attempt < 3; attempt++)
            {
                IntPtr buffer = Marshal.AllocHGlobal(size);
                try
                {
                    int bufferSize = size;
                    status = GetExtendedTcpTable(buffer, ref bufferSize, false, addressFamily,
                        TCP_TABLE_OWNER_PID_LISTENER, 0);
                    if (status == ERROR_INSUFFICIENT_BUFFER)
                    {
                        size = bufferSize + 16;
                        continue;
                    }
                    if (status != NO_ERROR)
                    {
                        return;
                    }
                    int count = Marshal.ReadInt32(buffer);
                    int maxRows = (bufferSize - 4) / rowSize;
                    if (count < 0 || count > maxRows)
                    {
                        count = Math.Max(0, maxRows);
                    }
                    for (int i = 0; i < count; i++)
                    {
                        IntPtr row = IntPtr.Add(buffer, 4 + i * rowSize);
                        int state = Marshal.ReadInt32(row, stateOffset);
                        if (state != (int)MIB_TCP_STATE_LISTEN)
                        {
                            continue;
                        }
                        uint rawPort = (uint)Marshal.ReadInt32(row, portOffset);
                        if (ConvertPort(rawPort) != port)
                        {
                            continue;
                        }
                        int pid = Marshal.ReadInt32(row, pidOffset);
                        if (pid > 0)
                        {
                            result.Add(pid);
                        }
                    }
                    return;
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
        }

        private static int ConvertPort(uint raw)
        {
            int value = (int)(raw & 0xFFFF);
            return ((value & 0xFF) << 8) | ((value >> 8) & 0xFF);
        }
    }
}
