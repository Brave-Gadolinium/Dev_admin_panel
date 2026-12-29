using System;
using System.Collections.Generic;
using System.Net;

namespace Pult
{
    public static class NetworkText
    {
        public static string DescribeProcess(NetworkSocketInfo socket)
        {
            if (socket == null) return "неизвестный процесс";
            if (string.IsNullOrEmpty(socket.ProcessName)) return "PID " + socket.Pid;
            return socket.ProcessName + " (PID " + socket.Pid + ")";
        }
    }

    public enum PortUsageState
    {
        Unknown,
        Free,
        Own,
        OtherProgram,
        Foreign
    }

    /// <summary>Одно TCP-соединение или слушающий сокет из системной таблицы.</summary>
    public sealed class NetworkSocketInfo
    {
        public string Protocol { get; set; }
        public bool IsIPv6 { get; set; }
        public string LocalAddress { get; set; }
        public int LocalPort { get; set; }
        public string RemoteAddress { get; set; }
        public int RemotePort { get; set; }
        public int State { get; set; }
        public string StateName { get; set; }
        public int Pid { get; set; }
        public string ProcessName { get; set; }
        /// <summary>Входящее соединение: локальный порт совпадает с портом слушателя этой же программы.</summary>
        public bool Inbound { get; set; }

        public NetworkSocketInfo()
        {
            Protocol = "TCP";
            LocalAddress = "";
            RemoteAddress = "";
            StateName = "";
            ProcessName = "";
        }

        public bool IsListening
        {
            get { return State == 2; }
        }

        public string LocalEndpoint
        {
            get { return FormatEndpoint(LocalAddress, LocalPort); }
        }

        public string RemoteEndpoint
        {
            get { return FormatEndpoint(RemoteAddress, RemotePort); }
        }

        public static string FormatEndpoint(string address, int port)
        {
            string value = address ?? "";
            if (value.IndexOf(':') >= 0)
            {
                return "[" + value + "]:" + port;
            }
            return value + ":" + port;
        }

        public static string GetStateName(int state)
        {
            switch (state)
            {
                case 1: return "CLOSED";
                case 2: return "LISTEN";
                case 3: return "SYN_SENT";
                case 4: return "SYN_RCVD";
                case 5: return "ESTABLISHED";
                case 6: return "FIN_WAIT1";
                case 7: return "FIN_WAIT2";
                case 8: return "CLOSE_WAIT";
                case 9: return "CLOSING";
                case 10: return "LAST_ACK";
                case 11: return "TIME_WAIT";
                case 12: return "DELETE_TCB";
                default: return "UNKNOWN";
            }
        }

        public static string GetStateTitle(int state)
        {
            switch (state)
            {
                case 3: return "устанавливается…";
                case 4: return "входящее подключение…";
                case 5: return "соединение установлено";
                case 6:
                case 7: return "соединение завершается";
                case 8: return "ожидает закрытия";
                case 9:
                case 10: return "соединение завершается";
                default: return GetStateName(state);
            }
        }

        /// <summary>
        /// Порядок для списка на экране: сначала исходящие, затем входящие.
        /// Внутри направления выше внешние соединения и соединения к службам
        /// (MySQL, Redis, HTTPS), ниже — локальные подключения к эфемерным портам.
        /// </summary>
        public static int CompareForDisplay(NetworkSocketInfo a, NetworkSocketInfo b)
        {
            if (ReferenceEquals(a, b)) return 0;
            if (a == null) return 1;
            if (b == null) return -1;
            int direction = a.Inbound.CompareTo(b.Inbound);
            if (direction != 0) return direction;
            int priority = DisplayPriority(b).CompareTo(DisplayPriority(a));
            if (priority != 0) return priority;
            int endpoint = string.Compare(a.RemoteEndpoint, b.RemoteEndpoint, StringComparison.OrdinalIgnoreCase);
            if (endpoint != 0) return endpoint;
            return a.LocalPort.CompareTo(b.LocalPort);
        }

        private static int DisplayPriority(NetworkSocketInfo socket)
        {
            int score = socket.State == 5 ? 2 : 1; // установленное соединение важнее переходного
            int port = socket.RemotePort;
            if (port > 0 && port < 1024) score += 30;
            else if (port >= 1024 && port < 49152) score += 20; // службы и зарегистрированные порты
            else if (port > 0) score += 5; // эфемерные порты клиентов
            if (IsExternal(socket.RemoteAddress)) score += 100;
            return score;
        }

        private static bool IsExternal(string addressText)
        {
            IPAddress address;
            if (string.IsNullOrEmpty(addressText) || !IPAddress.TryParse(addressText, out address)) return false;
            if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any)) return false;
            if (address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast) return false;
            byte[] bytes = address.GetAddressBytes();
            if (bytes.Length == 4 && bytes[0] == 169 && bytes[1] == 254) return false; // link-local IPv4
            return true;
        }
    }

    /// <summary>Состояние одного объявленного порта программы.</summary>
    public sealed class NetworkPortInfo
    {
        public int Port { get; set; }
        public PortUsageState State { get; set; }
        public List<NetworkSocketInfo> Listeners { get; set; }
        public string OtherProgramId { get; set; }
        public string OtherProgramName { get; set; }

        public NetworkPortInfo()
        {
            State = PortUsageState.Unknown;
            Listeners = new List<NetworkSocketInfo>();
            OtherProgramId = "";
            OtherProgramName = "";
        }
    }

    /// <summary>Сетевой срез одной карточки: порты, их владельцы и сокеты её процессов.</summary>
    public sealed class ProgramNetworkInfo
    {
        public string ProgramId { get; set; }
        public List<NetworkPortInfo> Ports { get; set; }
        public List<NetworkSocketInfo> Sockets { get; set; }
        public string Error { get; set; }

        public ProgramNetworkInfo()
        {
            ProgramId = "";
            Ports = new List<NetworkPortInfo>();
            Sockets = new List<NetworkSocketInfo>();
            Error = "";
        }

        public bool HasError
        {
            get { return !string.IsNullOrEmpty(Error); }
        }

        public List<NetworkSocketInfo> GetListeners()
        {
            List<NetworkSocketInfo> result = new List<NetworkSocketInfo>();
            foreach (NetworkSocketInfo socket in Sockets)
            {
                if (socket.IsListening) result.Add(socket);
            }
            return result;
        }

        public List<NetworkSocketInfo> GetActiveConnections()
        {
            List<NetworkSocketInfo> result = new List<NetworkSocketInfo>();
            foreach (NetworkSocketInfo socket in Sockets)
            {
                if (socket.State == 1 || socket.State == 2 || socket.State == 11 || socket.State == 12)
                {
                    continue;
                }
                result.Add(socket);
            }
            return result;
        }

        public int CountOwnListeningPorts()
        {
            int count = 0;
            foreach (NetworkPortInfo port in Ports)
            {
                if (port.State == PortUsageState.Own) count++;
            }
            return count;
        }

        public int CountConflicts()
        {
            int count = 0;
            foreach (NetworkPortInfo port in Ports)
            {
                if (port.State == PortUsageState.Foreign || port.State == PortUsageState.OtherProgram)
                {
                    count++;
                }
            }
            return count;
        }
    }
}
