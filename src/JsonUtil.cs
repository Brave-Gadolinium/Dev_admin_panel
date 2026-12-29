using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Pult;

namespace Pult
{
    internal static class JsonUtil
    {
        public static string Escape(string value)
        {
            if (value == null)
            {
                return "\"\"";
            }

            StringBuilder sb = new StringBuilder(value.Length + 16);
            sb.Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32)
                        {
                            sb.Append("\\u");
                            sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        public static string ConfigToJson(PanelConfig config)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("{\r\n");
            sb.Append("  \"schemaVersion\": ");
            sb.Append(config.SchemaVersion.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\r\n");
            sb.Append("  \"programs\": [");
            if (config.Programs.Count > 0)
            {
                sb.Append("\r\n");
            }
            for (int i = 0; i < config.Programs.Count; i++)
            {
                ProgramProfile p = config.Programs[i];
                sb.Append("    {\r\n");
                sb.Append("      \"id\": ").Append(Escape(p.Id)).Append(",\r\n");
                sb.Append("      \"name\": ").Append(Escape(p.Name)).Append(",\r\n");
                sb.Append("      \"folder\": ").Append(Escape(p.Folder)).Append(",\r\n");
                sb.Append("      \"command\": ").Append(Escape(p.Command)).Append(",\r\n");
                sb.Append("      \"workingDirectory\": ").Append(Escape(p.WorkingDirectory)).Append(",\r\n");
                sb.Append("      \"webUrl\": ").Append(Escape(p.WebUrl)).Append(",\r\n");
                sb.Append("      \"ports\": [");
                List<int> ports = p.Ports ?? new List<int>();
                for (int j = 0; j < ports.Count; j++)
                {
                    if (j > 0) sb.Append(", ");
                    sb.Append(ports[j].ToString(CultureInfo.InvariantCulture));
                }
                sb.Append("],\r\n");
                sb.Append("      \"accent\": ").Append(Escape(p.Accent)).Append("\r\n");
                sb.Append("    }");
                if (i < config.Programs.Count - 1)
                {
                    sb.Append(",");
                }
                sb.Append("\r\n");
            }
            if (config.Programs.Count > 0)
            {
                sb.Append("  ");
            }
            sb.Append("]\r\n");
            sb.Append("}\r\n");
            return sb.ToString();
        }

        public static string StateToJson(PanelState state)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("{\r\n  \"runs\": {");
            List<string> keys = new List<string>(state.Runs.Keys);
            keys.Sort(StringComparer.Ordinal);
            for (int i = 0; i < keys.Count; i++)
            {
                string key = keys[i];
                RunRecord run = state.Runs[key];
                sb.Append(i == 0 ? "\r\n" : ",\r\n");
                sb.Append("    ").Append(Escape(key)).Append(": {\r\n");
                sb.Append("      \"jobName\": ").Append(Escape(run.JobName)).Append(",\r\n");
                sb.Append("      \"pid\": ").Append(run.Pid.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
                sb.Append("      \"startedUtc\": ").Append(Escape(run.StartedUtc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture))).Append(",\r\n");
                sb.Append("      \"rootCreationTicks\": ").Append(run.RootCreationTicks.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
                sb.Append("      \"processes\": [");
                if (run.Processes != null && run.Processes.Count > 0)
                {
                    sb.Append("\r\n");
                    for (int j = 0; j < run.Processes.Count; j++)
                    {
                        ProcessIdentity process = run.Processes[j];
                        sb.Append("        { \"pid\": ").Append(process.Pid.ToString(CultureInfo.InvariantCulture))
                            .Append(", \"creationTicks\": ").Append(process.CreationTicks.ToString(CultureInfo.InvariantCulture)).Append(" }");
                        if (j < run.Processes.Count - 1) sb.Append(",");
                        sb.Append("\r\n");
                    }
                    sb.Append("      ");
                }
                sb.Append("]\r\n");
                sb.Append("    }");
            }
            if (keys.Count > 0)
            {
                sb.Append("\r\n  ");
            }
            sb.Append("}\r\n}\r\n");
            return sb.ToString();
        }

        public static string FormatUtc(DateTime value)
        {
            return value.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
        }

        public static DateTime? ParseUtc(string value)
        {
            DateTime parsed;
            if (!string.IsNullOrEmpty(value) &&
                DateTime.TryParse(value, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out parsed))
            {
                return parsed;
            }
            return null;
        }
    }
}
