using System;
using System.Collections.Generic;

namespace LocalFanControl
{
    public sealed class FanController
    {
        private readonly FanHardware _hardware;
        private readonly AppConfig _config;
        private double _lastDuty = -1;
        private double? _lastDecisionTemperature;
        private string _lastSourceId;
        private bool _running;

        public FanController(FanHardware hardware, AppConfig config)
        {
            _hardware = hardware;
            _config = config;
        }

        public bool IsRunning { get { return _running; } }
        public double LastDuty { get { return _lastDuty; } }
        public double TargetDuty { get; private set; }
        public string LastSourceId { get { return _lastSourceId; } }

        public void Start()
        {
            if (_running)
                return;
            if (_hardware == null || !_hardware.CanControl)
                throw new InvalidOperationException(_hardware == null ? "硬件尚未就绪。" : _hardware.StatusMessage);

            _config.Validate();
            List<int> channels = FanPolicy.NormalizeChannels(_config.EnabledChannels);
            if (string.IsNullOrWhiteSpace(_config.TemperatureSource))
                throw new InvalidOperationException("请选择温度源后再启动温控。");

            _running = true;
            _lastDuty = -1;
            _lastDecisionTemperature = null;
            _lastSourceId = null;
            TargetDuty = _config.FailsafeDuty;
            _hardware.SetFanDuty(channels, _config.FailsafeDuty);
            _lastDuty = _config.FailsafeDuty;
        }

        public void ResetTracking()
        {
            _lastDuty = -1;
            _lastDecisionTemperature = null;
            _lastSourceId = null;
        }

        public HardwareSnapshot Tick()
        {
            HardwareSnapshot snapshot = _hardware.Update();
            if (!_running)
                return snapshot;

            List<int> channels = FanPolicy.NormalizeChannels(_config.EnabledChannels);
            TemperatureReading reading = snapshot.FindTemperature(_config.TemperatureSource);
            if (reading == null || !reading.Value.HasValue)
            {
                ApplyFailsafe("温度源“" + (reading != null ? reading.DisplayName : _config.TemperatureSource) + "”读取失败，已切换到安全占空比。");
                return snapshot;
            }

            double temperature = reading.Value.Value;
            if (!string.Equals(_lastSourceId, _config.TemperatureSource, StringComparison.Ordinal))
            {
                _lastSourceId = _config.TemperatureSource;
                _lastDuty = -1;
                _lastDecisionTemperature = null;
            }

            if (_config.Strategy == ControlStrategy.FixedDuty)
            {
                double fixedTarget = _config.FixedDuty;
                if (_lastDuty < 0 || Math.Abs(fixedTarget - _lastDuty) > 0.1)
                    ApplyDuty(channels, fixedTarget);
                TargetDuty = fixedTarget;
                _lastDecisionTemperature = temperature;
                return snapshot;
            }

            double target = CurveMath.DutyForTemperature(_config.Curve, temperature);
            TargetDuty = target;
            bool shouldApply = CurveMath.ShouldApplyDuty(target, _lastDuty, temperature, _lastDecisionTemperature, _config.Hysteresis);
            if (shouldApply)
            {
                ApplyDuty(channels, target);
                _lastDecisionTemperature = temperature;
            }
            return snapshot;
        }

        public void Stop()
        {
            if (!_running && _lastDuty < 0)
                return;
            try
            {
                if (_hardware != null && _hardware.CanControl)
                {
                    List<int> channels = FanPolicy.NormalizeChannels(_config.EnabledChannels);
                    _hardware.SetFanDuty(channels, _config.FailsafeDuty);
                    _hardware.RestoreFanDefaults(channels);
                }
            }
            finally
            {
                _running = false;
                _lastDuty = -1;
                _lastDecisionTemperature = null;
                _lastSourceId = null;
            }
        }

        public void ApplyFailsafe(string reason)
        {
            if (_hardware == null || !_hardware.CanControl)
                return;
            List<int> channels = FanPolicy.NormalizeChannels(_config.EnabledChannels);
            double failsafe = _config.FailsafeDuty;
            bool alreadyApplied = _lastSourceId == null && Math.Abs(_lastDuty - failsafe) < 0.01;
            if (!alreadyApplied)
                _hardware.SetFanDuty(channels, failsafe);
            _lastDuty = failsafe;
            TargetDuty = failsafe;
            _lastDecisionTemperature = null;
            _lastSourceId = null;
        }

        private void ApplyDuty(List<int> channels, double duty)
        {
            _hardware.SetFanDuty(channels, duty);
            _lastDuty = duty;
            TargetDuty = duty;
        }
    }
}
