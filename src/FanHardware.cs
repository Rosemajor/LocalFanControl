using System;
using System.Collections.Generic;
using System.Linq;
using LibreHardwareMonitor.Hardware;

namespace LocalFanControl
{
    public sealed class FanReading
    {
        public string Id { get; set; }
        public int? Channel { get; set; }
        public string Name { get; set; }
        public string Group { get; set; }
        public bool Controllable { get; set; }
        public bool Available { get; set; }
        public double Rpm { get; set; }
        public double? Duty { get; set; }
        public ControlMode Mode { get; set; }
    }

    public sealed class TemperatureReading
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Group { get; set; }
        public string DisplayName { get; set; }
        public double? Value { get; set; }
    }

    public sealed class ControlState
    {
        public string Identifier { get; set; }
        public int Index { get; set; }
        public ControlMode Mode { get; set; }
        public double Duty { get; set; }
    }

    public sealed class HardwareSnapshot
    {
        public List<TemperatureReading> Temperatures { get; set; }
        public string DefaultTemperatureSourceId { get; set; }
        public List<FanReading> Fans { get; set; }
        public string Motherboard { get; set; }
        public string GpuName { get; set; }
        public string Chip { get; set; }
        public bool CanControl { get; set; }
        public string StatusMessage { get; set; }
        public double? CpuPercent { get; set; }
        public ulong MemoryTotalBytes { get; set; }
        public ulong MemoryUsedBytes { get; set; }
        public double MemoryPercent { get; set; }
        public ulong GpuMemoryTotalBytes { get; set; }
        public ulong GpuMemoryUsedBytes { get; set; }
        public double GpuMemoryPercent { get; set; }

        public HardwareSnapshot()
        {
            Temperatures = new List<TemperatureReading>();
            Fans = new List<FanReading>();
        }

        public TemperatureReading FindTemperature(string id)
        {
            if (string.IsNullOrEmpty(id))
                return null;
            foreach (TemperatureReading reading in Temperatures)
            {
                if (string.Equals(reading.Id, id, StringComparison.Ordinal))
                    return reading;
            }
            return null;
        }
    }

    public sealed class FanHardware : IDisposable
    {
        private const string ExpectedBoard = "ASUS TUF GAMING B650M-PLUS WIFI";
        private const string ExpectedChip = "NCT6799D";
        private const string ChipIdentifier = "/lpc/nct6799d/0";

        private sealed class FanDefinition
        {
            public string Id;
            public int? Channel;
            public string Name;
            public string Group;
            public bool Controllable;
            public ISensor FanSensor;
            public ISensor ControlSensor;
        }

        private sealed class TemperatureEntry
        {
            public string Id;
            public string Name;
            public string Group;
            public string DisplayName;
            public string HardwareName;
            public ISensor Sensor;
            public int Priority;
            public bool IsPrimaryGpuCore;
        }

        private readonly Computer _computer;
        private readonly SystemUsage _systemUsage = new SystemUsage();
        private readonly List<FanDefinition> _fanDefinitions = new List<FanDefinition>();
        private readonly Dictionary<int, ISensor> _chassisControls = new Dictionary<int, ISensor>();
        private readonly List<TemperatureEntry> _temperatureEntries = new List<TemperatureEntry>();
        private ISensor _gpuMemoryUsed;
        private ISensor _gpuMemoryTotal;
        private IHardware _motherboard;
        private IHardware _gpu;
        private IHardware _superIo;
        private bool _disposed;

        public FanHardware()
        {
            _computer = new Computer();
        }

        public string MotherboardName { get; private set; }
        public string GpuName { get; private set; }
        public string ChipName { get; private set; }
        public string DefaultTemperatureSourceId { get; private set; }
        public bool CanControl { get; private set; }
        public string StatusMessage { get; private set; }

        public void Open()
        {
            if (_disposed)
                throw new ObjectDisposedException("FanHardware");

            _computer.IsMotherboardEnabled = true;
            _computer.IsGpuEnabled = true;
            _computer.IsCpuEnabled = true;
            _computer.IsMemoryEnabled = false;
            _computer.IsStorageEnabled = false;
            _computer.IsNetworkEnabled = false;
            _computer.IsControllerEnabled = false;
            _computer.Open();
            UpdateTree(_computer);
            ResolveSensors();
        }

        public void Rescan()
        {
            if (_disposed)
                throw new ObjectDisposedException("FanHardware");
            try
            {
                _computer.Close();
            }
            catch
            {
            }
            _computer.Open();
            UpdateTree(_computer);
            ResolveSensors();
        }

        public HardwareSnapshot Update()
        {
            if (_disposed)
                throw new ObjectDisposedException("FanHardware");
            UpdateTree(_computer);
            SystemUsageSnapshot usage = _systemUsage.Update();
            ulong gpuMemoryUsed = (ulong)((_gpuMemoryUsed != null && _gpuMemoryUsed.Value.HasValue ? _gpuMemoryUsed.Value.Value : 0) * 1024 * 1024);
            ulong gpuMemoryTotal = (ulong)((_gpuMemoryTotal != null && _gpuMemoryTotal.Value.HasValue ? _gpuMemoryTotal.Value.Value : 0) * 1024 * 1024);
            double gpuMemoryPercent = gpuMemoryTotal > 0 ? gpuMemoryUsed * 100.0 / gpuMemoryTotal : 0;

            var snapshot = new HardwareSnapshot
            {
                Motherboard = MotherboardName,
                GpuName = GpuName,
                Chip = ChipName,
                CanControl = CanControl,
                StatusMessage = StatusMessage,
                DefaultTemperatureSourceId = DefaultTemperatureSourceId,
                CpuPercent = usage.CpuPercent,
                MemoryTotalBytes = usage.MemoryTotalBytes,
                MemoryUsedBytes = usage.MemoryUsedBytes,
                MemoryPercent = usage.MemoryPercent,
                GpuMemoryTotalBytes = gpuMemoryTotal,
                GpuMemoryUsedBytes = gpuMemoryUsed,
                GpuMemoryPercent = gpuMemoryPercent
            };

            foreach (TemperatureEntry entry in _temperatureEntries)
            {
                snapshot.Temperatures.Add(new TemperatureReading
                {
                    Id = entry.Id,
                    Name = entry.Name,
                    Group = entry.Group,
                    DisplayName = entry.DisplayName,
                    Value = entry.Sensor != null ? entry.Sensor.Value : null
                });
            }

            foreach (FanDefinition definition in _fanDefinitions)
            {
                double rpm = definition.FanSensor != null && definition.FanSensor.Value.HasValue ? definition.FanSensor.Value.Value : 0;
                double? duty = definition.ControlSensor != null && definition.ControlSensor.Value.HasValue
                    ? (double?)definition.ControlSensor.Value.Value
                    : null;
                ControlMode mode = ControlMode.Undefined;
                if (definition.ControlSensor != null && definition.ControlSensor.Control != null && definition.Group != "显卡")
                    mode = definition.ControlSensor.Control.ControlMode;
                if (definition.Controllable && mode != ControlMode.Software)
                    duty = null;
                snapshot.Fans.Add(new FanReading
                {
                    Id = definition.Id,
                    Channel = definition.Channel,
                    Name = definition.Name,
                    Group = definition.Group,
                    Controllable = definition.Controllable,
                    Available = definition.FanSensor != null && definition.FanSensor.Value.HasValue && (definition.Group == "显卡" || definition.ControlSensor != null),
                    Rpm = rpm,
                    Duty = duty,
                    Mode = mode
                });
            }
            return snapshot;
        }

        public List<ControlState> GetControlStates()
        {
            var states = new List<ControlState>();
            if (_superIo == null)
                return states;
            foreach (ISensor sensor in _superIo.Sensors)
            {
                if (sensor.SensorType != SensorType.Control || sensor.Control == null)
                    continue;
                states.Add(new ControlState
                {
                    Identifier = sensor.Identifier.ToString(),
                    Index = sensor.Index,
                    Mode = sensor.Control.ControlMode,
                    Duty = sensor.Value.HasValue ? sensor.Value.Value : 0
                });
            }
            return states;
        }

        public List<TemperatureReading> GetTemperatureSources()
        {
            var result = new List<TemperatureReading>();
            foreach (TemperatureEntry entry in _temperatureEntries)
            {
                result.Add(new TemperatureReading
                {
                    Id = entry.Id,
                    Name = entry.Name,
                    Group = entry.Group,
                    DisplayName = entry.DisplayName,
                    Value = entry.Sensor != null ? entry.Sensor.Value : null
                });
            }
            return result;
        }

        public void SetFanDuty(IEnumerable<int> channels, double duty)
        {
            if (!CanControl)
                throw new InvalidOperationException("硬件映射未通过校验，禁止写入风扇。");
            if (double.IsNaN(duty) || duty < 0 || duty > 100)
                throw new ArgumentOutOfRangeException("duty", "占空比必须在 0 到 100% 之间。");

            List<int> normalized = FanPolicy.NormalizeChannels(channels);
            foreach (int channel in normalized)
            {
                ISensor sensor;
                if (!_chassisControls.TryGetValue(channel, out sensor) || sensor == null || sensor.Control == null)
                    throw new InvalidOperationException("机箱风扇控制通道不完整，禁止写入。");
                sensor.Control.SetSoftware((float)duty);
            }
        }

        public void SetChassisDuty(double duty)
        {
            SetFanDuty(FanPolicy.ControllableChannels, duty);
        }

        public void RestoreFanDefaults(IEnumerable<int> channels)
        {
            if (!CanControl)
                return;
            List<int> normalized = FanPolicy.NormalizeChannels(channels);
            foreach (int channel in normalized)
            {
                ISensor sensor;
                if (_chassisControls.TryGetValue(channel, out sensor) && sensor != null && sensor.Control != null)
                    sensor.Control.SetDefault();
            }
        }

        public void RestoreChassisDefaults()
        {
            RestoreFanDefaults(FanPolicy.ControllableChannels);
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            try
            {
                if (CanControl)
                    RestoreChassisDefaults();
            }
            catch
            {
            }
            try
            {
                _computer.Close();
            }
            catch
            {
            }
            _disposed = true;
        }

        private void ResolveSensors()
        {
            _fanDefinitions.Clear();
            _chassisControls.Clear();
            _temperatureEntries.Clear();
            _gpuMemoryUsed = null;
            _gpuMemoryTotal = null;

            _motherboard = FindHardware(_computer, HardwareType.Motherboard, ExpectedBoard);
            _gpu = FindHardware(_computer, HardwareType.GpuNvidia, null);
            _superIo = FindHardware(_computer, HardwareType.SuperIO, ExpectedChip);
            MotherboardName = _motherboard != null ? _motherboard.Name : "未识别";
            GpuName = _gpu != null ? _gpu.Name : "未识别 NVIDIA GPU";
            ChipName = _superIo != null ? _superIo.Name : "未识别";

            bool boardMatches = _motherboard != null && MotherboardName.IndexOf(ExpectedBoard, StringComparison.OrdinalIgnoreCase) >= 0;
            bool chipMatches = _superIo != null && _superIo.Identifier.ToString().IndexOf(ChipIdentifier, StringComparison.OrdinalIgnoreCase) == 0;
            bool mappingVerified = boardMatches && chipMatches;

            ResolveBoardFans(mappingVerified);
            ResolveGpuFans();
            ResolveTemperatures();

            _gpuMemoryUsed = FindSensor(_gpu, SensorType.SmallData, "GPU Memory Used");
            _gpuMemoryTotal = FindSensor(_gpu, SensorType.SmallData, "GPU Memory Total");

            bool chassisComplete = true;
            foreach (int channel in FanPolicy.ControllableChannels)
            {
                ISensor control;
                if (!_chassisControls.TryGetValue(channel, out control) || control == null || control.Control == null)
                    chassisComplete = false;
            }

            if (!boardMatches)
            {
                CanControl = false;
                StatusMessage = "主板型号不匹配，已禁止写入。";
            }
            else if (!chipMatches)
            {
                CanControl = false;
                StatusMessage = "未找到 NCT6799D 控制芯片，已禁止写入。";
            }
            else if (!chassisComplete)
            {
                CanControl = false;
                StatusMessage = "机箱风扇控制传感器不完整，已禁止写入。";
            }
            else if (_temperatureEntries.Count == 0)
            {
                CanControl = false;
                StatusMessage = "未发现可用温度传感器，已禁止写入。";
            }
            else
            {
                CanControl = true;
                int controllable = _fanDefinitions.Count(f => f.Controllable);
                StatusMessage = "已识别 " + _fanDefinitions.Count + " 路风扇，可温控机箱风扇 " + controllable + " 路；CPU / CPU OPT / AIO Pump / 显卡风扇只读。";
            }
        }

        private void ResolveBoardFans(bool mappingVerified)
        {
            if (_superIo == null)
                return;
            var boardFans = new List<FanDefinition>();
            foreach (ISensor sensor in _superIo.Sensors)
            {
                if (sensor.SensorType != SensorType.Fan)
                    continue;
                int index = sensor.Index;
                ISensor control = FindSensor(_superIo, SensorType.Control, index);
                BoardFanMeta meta = GetBoardFanMeta(index);
                bool controllable = mappingVerified && meta.Controllable && control != null && control.Control != null;
                var definition = new FanDefinition
                {
                    Id = sensor.Identifier.ToString(),
                    Channel = index,
                    Name = mappingVerified ? meta.Name : "主板风扇 #" + (index + 1),
                    Group = mappingVerified ? meta.Group : "主板",
                    Controllable = controllable,
                    FanSensor = sensor,
                    ControlSensor = control
                };
                boardFans.Add(definition);
                if (controllable)
                    _chassisControls[index] = control;
            }
            boardFans.Sort((left, right) => (left.Channel ?? 0).CompareTo(right.Channel ?? 0));
            _fanDefinitions.AddRange(boardFans);
        }

        private void ResolveGpuFans()
        {
            foreach (IHardware hardware in AllHardware(_computer))
            {
                if (!hardware.HardwareType.ToString().StartsWith("Gpu", StringComparison.OrdinalIgnoreCase))
                    continue;
                foreach (ISensor sensor in hardware.Sensors)
                {
                    if (sensor.SensorType != SensorType.Fan)
                        continue;
                    ISensor control = FindSensor(hardware, SensorType.Control, sensor.Index);
                    bool nvidia = hardware.HardwareType == HardwareType.GpuNvidia;
                    _fanDefinitions.Add(new FanDefinition
                    {
                        Id = sensor.Identifier.ToString(),
                        Channel = null,
                        Name = nvidia ? "显卡风扇" : hardware.Name + " 风扇",
                        Group = "显卡",
                        Controllable = false,
                        FanSensor = sensor,
                        ControlSensor = control
                    });
                }
            }
        }

        private void ResolveTemperatures()
        {
            var entries = new List<TemperatureEntry>();
            int order = 0;
            foreach (IHardware hardware in AllHardware(_computer))
            {
                string group = TemperatureGroup(hardware);
                bool nvidia = hardware.HardwareType == HardwareType.GpuNvidia;
                foreach (ISensor sensor in hardware.Sensors)
                {
                    if (sensor.SensorType != SensorType.Temperature)
                        continue;
                    string name = sensor.Name;
                    int priority = 50 + order;
                    if (nvidia && name.Equals("GPU Core", StringComparison.OrdinalIgnoreCase))
                        priority = 0;
                    else if (nvidia && name.Equals("GPU Memory Junction", StringComparison.OrdinalIgnoreCase))
                        priority = 1;
                    else if (group == "显卡")
                        priority = 10 + order;
                    else if (group == "CPU")
                        priority = 20 + order;
                    else if (group == "主板")
                        priority = 30 + order;
                    entries.Add(new TemperatureEntry
                    {
                        Id = sensor.Identifier.ToString(),
                        Name = name,
                        Group = group,
                        DisplayName = group + " · " + name,
                        HardwareName = hardware.Name,
                        Sensor = sensor,
                        Priority = priority,
                        IsPrimaryGpuCore = nvidia && name.Equals("GPU Core", StringComparison.OrdinalIgnoreCase)
                    });
                    order++;
                }
            }

            entries.Sort((left, right) => left.Priority.CompareTo(right.Priority));
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (TemperatureEntry entry in entries)
            {
                int count;
                counts.TryGetValue(entry.DisplayName, out count);
                counts[entry.DisplayName] = count + 1;
            }
            foreach (TemperatureEntry entry in entries)
            {
                if (counts[entry.DisplayName] > 1)
                    entry.DisplayName = entry.DisplayName + " · " + entry.HardwareName;
            }

            _temperatureEntries.AddRange(entries);
            TemperatureEntry preferred = entries.FirstOrDefault(e => e.IsPrimaryGpuCore);
            if (preferred == null)
                preferred = entries.FirstOrDefault(e => e.Group == "显卡");
            if (preferred == null)
                preferred = entries.FirstOrDefault();
            DefaultTemperatureSourceId = preferred != null ? preferred.Id : null;
        }

        private static string TemperatureGroup(IHardware hardware)
        {
            if (hardware.HardwareType == HardwareType.GpuNvidia ||
                hardware.HardwareType == HardwareType.GpuAmd ||
                hardware.HardwareType.ToString().StartsWith("Gpu", StringComparison.OrdinalIgnoreCase))
                return "显卡";
            if (hardware.HardwareType == HardwareType.Cpu)
                return "CPU";
            if (hardware.HardwareType == HardwareType.Motherboard || hardware.HardwareType == HardwareType.SuperIO)
                return "主板";
            return hardware.HardwareType.ToString();
        }

        private struct BoardFanMeta
        {
            public string Name;
            public string Group;
            public bool Controllable;
        }

        private static BoardFanMeta GetBoardFanMeta(int index)
        {
            switch (index)
            {
                case 0:
                    return new BoardFanMeta { Name = "Chassis Fan 1", Group = "机箱", Controllable = true };
                case 1:
                    return new BoardFanMeta { Name = "CPU Fan", Group = "CPU", Controllable = false };
                case 2:
                    return new BoardFanMeta { Name = "Chassis Fan 2", Group = "机箱", Controllable = true };
                case 3:
                    return new BoardFanMeta { Name = "Chassis Fan 3", Group = "机箱", Controllable = true };
                case 4:
                    return new BoardFanMeta { Name = "CPU OPT", Group = "CPU", Controllable = false };
                case 5:
                    return new BoardFanMeta { Name = "预留通道 6", Group = "预留", Controllable = false };
                case 6:
                    return new BoardFanMeta { Name = "AIO Pump", Group = "水泵", Controllable = false };
                default:
                    return new BoardFanMeta { Name = "风扇通道 " + (index + 1), Group = "主板", Controllable = false };
            }
        }

        private static IEnumerable<IHardware> AllHardware(IComputer computer)
        {
            foreach (IHardware hardware in computer.Hardware)
            {
                yield return hardware;
                foreach (IHardware subHardware in hardware.SubHardware)
                    yield return subHardware;
            }
        }

        private static void UpdateTree(IElement element)
        {
            IComputer computer = element as IComputer;
            if (computer != null)
            {
                foreach (IHardware hardware in computer.Hardware)
                    UpdateTree(hardware);
                return;
            }
            IHardware hardwareNode = element as IHardware;
            if (hardwareNode == null)
                return;
            hardwareNode.Update();
            foreach (IHardware subHardware in hardwareNode.SubHardware)
                UpdateTree(subHardware);
        }

        private static IHardware FindHardware(IElement element, HardwareType type, string nameContains)
        {
            IComputer computer = element as IComputer;
            if (computer != null)
            {
                foreach (IHardware hardware in computer.Hardware)
                {
                    IHardware match = FindHardware(hardware, type, nameContains);
                    if (match != null)
                        return match;
                }
                return null;
            }
            IHardware hardwareNode = element as IHardware;
            if (hardwareNode == null)
                return null;
            if (hardwareNode.HardwareType == type &&
                (nameContains == null || hardwareNode.Name.IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) >= 0))
                return hardwareNode;
            foreach (IHardware subHardware in hardwareNode.SubHardware)
            {
                IHardware match = FindHardware(subHardware, type, nameContains);
                if (match != null)
                    return match;
            }
            return null;
        }

        private static ISensor FindSensor(IHardware hardware, SensorType type, int index)
        {
            if (hardware == null)
                return null;
            foreach (ISensor sensor in hardware.Sensors)
            {
                if (sensor.SensorType == type && sensor.Index == index)
                    return sensor;
            }
            return null;
        }

        private static ISensor FindSensor(IHardware hardware, SensorType type, string name)
        {
            if (hardware == null)
                return null;
            foreach (ISensor sensor in hardware.Sensors)
            {
                if (sensor.SensorType == type && sensor.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                    return sensor;
            }
            return null;
        }
    }
}
