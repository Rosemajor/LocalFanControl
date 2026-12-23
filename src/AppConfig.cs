using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml.Linq;

namespace LocalFanControl
{
    public enum ControlStrategy
    {
        Curve,
        FixedDuty
    }

    public sealed class AppConfig
    {
        public List<CurvePoint> Curve { get; set; }
        public double Hysteresis { get; set; }
        public int IntervalSeconds { get; set; }
        public double FailsafeDuty { get; set; }
        public bool AutoStart { get; set; }
        public bool AutoControl { get; set; }
        public string TemperatureSource { get; set; }
        public ControlStrategy Strategy { get; set; }
        public double FixedDuty { get; set; }
        public List<int> EnabledChannels { get; set; }
        public bool McpEnabled { get; set; }
        public int McpPort { get; set; }

        public AppConfig()
        {
            Curve = new List<CurvePoint>
            {
                new CurvePoint(30, 30),
                new CurvePoint(45, 40),
                new CurvePoint(55, 50),
                new CurvePoint(65, 70),
                new CurvePoint(75, 90),
                new CurvePoint(85, 100)
            };
            Hysteresis = 3;
            IntervalSeconds = 2;
            FailsafeDuty = 70;
            AutoStart = false;
            AutoControl = false;
            TemperatureSource = "";
            Strategy = ControlStrategy.Curve;
            FixedDuty = 50;
            EnabledChannels = new List<int>(FanPolicy.ControllableChannels);
            McpEnabled = true;
            McpPort = 18765;
        }

        public static AppConfig Load(string path)
        {
            var config = new AppConfig();
            if (!File.Exists(path))
                return config;

            XDocument document = XDocument.Load(path);
            XElement root = document.Root;
            if (root == null)
                return config;

            XElement curve = root.Element("curve");
            if (curve != null)
            {
                var parsed = CurveMath.Parse(curve.Value);
                config.Curve = parsed;
            }
            config.Hysteresis = ReadDouble(root, "hysteresis", config.Hysteresis, 0, 15);
            config.IntervalSeconds = (int)ReadDouble(root, "intervalSeconds", config.IntervalSeconds, 1, 30);
            config.FailsafeDuty = ReadDouble(root, "failsafeDuty", config.FailsafeDuty, 30, 100);
            config.AutoStart = ReadBool(root, "autoStart", config.AutoStart);
            config.AutoControl = ReadBool(root, "autoControl", config.AutoControl);
            config.TemperatureSource = ReadString(root, "temperatureSource", "", 512);
            config.Strategy = ReadStrategy(root, "controlMode", config.Strategy);
            config.FixedDuty = ReadDouble(root, "fixedDuty", config.FixedDuty, 0, 100);
            config.McpEnabled = ReadBool(root, "mcpEnabled", config.McpEnabled);
            config.McpPort = (int)ReadDouble(root, "mcpPort", config.McpPort, 1024, 65535);

            XElement channels = root.Element("enabledChannels");
            if (channels != null)
            {
                List<int> parsedChannels = FanPolicy.ParseChannelList(channels.Value);
                if (parsedChannels.Count > 0)
                    config.EnabledChannels = parsedChannels;
            }
            return config;
        }

        public void Save(string path)
        {
            Validate();
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var root = new XElement("config",
                new XElement("version", "2"),
                new XElement("curve", CurveMath.Format(Curve)),
                new XElement("hysteresis", Hysteresis.ToString("0.##", CultureInfo.InvariantCulture)),
                new XElement("intervalSeconds", IntervalSeconds.ToString(CultureInfo.InvariantCulture)),
                new XElement("failsafeDuty", FailsafeDuty.ToString("0.##", CultureInfo.InvariantCulture)),
                new XElement("autoStart", AutoStart ? "1" : "0"),
                new XElement("autoControl", AutoControl ? "1" : "0"),
                new XElement("temperatureSource", TemperatureSource ?? ""),
                new XElement("controlMode", Strategy == ControlStrategy.FixedDuty ? "fixed" : "curve"),
                new XElement("fixedDuty", FixedDuty.ToString("0.##", CultureInfo.InvariantCulture)),
                new XElement("enabledChannels", FanPolicy.FormatChannelList(EnabledChannels)),
                new XElement("mcpEnabled", McpEnabled ? "1" : "0"),
                new XElement("mcpPort", McpPort.ToString(CultureInfo.InvariantCulture)));

            string temporary = path + ".tmp";
            new XDocument(root).Save(temporary);
            if (File.Exists(path))
                File.Replace(temporary, path, null);
            else
                File.Move(temporary, path);
        }

        public void Validate()
        {
            if (Curve == null || Curve.Count < 2)
                throw new ArgumentException("温度曲线至少需要两个节点。");
            CurveMath.Parse(CurveMath.Format(Curve));
            if (double.IsNaN(Hysteresis) || Hysteresis < 0 || Hysteresis > 15)
                throw new ArgumentException("降温滞回必须在 0 到 15°C 之间。");
            if (IntervalSeconds < 1 || IntervalSeconds > 30)
                throw new ArgumentException("刷新间隔必须在 1 到 30 秒之间。");
            if (double.IsNaN(FailsafeDuty) || FailsafeDuty < 30 || FailsafeDuty > 100)
                throw new ArgumentException("安全占空比必须在 30 到 100% 之间。");
            if (double.IsNaN(FixedDuty) || FixedDuty < 0 || FixedDuty > 100)
                throw new ArgumentException("固定占空比必须在 0 到 100% 之间。");
            EnabledChannels = FanPolicy.NormalizeChannels(EnabledChannels);
            if (TemperatureSource == null)
                TemperatureSource = "";
            if (TemperatureSource.Length > 512 || TemperatureSource.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0)
                throw new ArgumentException("温度源标识无效。");
            if (McpPort < 1024 || McpPort > 65535)
                throw new ArgumentException("MCP 端口必须在 1024 到 65535 之间。");
        }

        private static double ReadDouble(XElement root, string name, double fallback, double minimum, double maximum)
        {
            XElement element = root.Element(name);
            if (element == null)
                return fallback;
            double value;
            if (!double.TryParse(element.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
                double.IsNaN(value) || value < minimum || value > maximum)
                return fallback;
            return value;
        }

        private static bool ReadBool(XElement root, string name, bool fallback)
        {
            XElement element = root.Element(name);
            if (element == null)
                return fallback;
            return element.Value == "1" || element.Value.Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        private static string ReadString(XElement root, string name, string fallback, int maximumLength)
        {
            XElement element = root.Element(name);
            if (element == null)
                return fallback;
            string value = element.Value == null ? "" : element.Value.Trim();
            if (value.Length > maximumLength || value.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0)
                return fallback;
            return value;
        }

        private static ControlStrategy ReadStrategy(XElement root, string name, ControlStrategy fallback)
        {
            XElement element = root.Element(name);
            if (element == null)
                return fallback;
            string value = element.Value.Trim();
            if (value.Equals("fixed", StringComparison.OrdinalIgnoreCase))
                return ControlStrategy.FixedDuty;
            if (value.Equals("curve", StringComparison.OrdinalIgnoreCase))
                return ControlStrategy.Curve;
            return fallback;
        }
    }
}
