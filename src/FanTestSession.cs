using System;

namespace LocalFanControl
{
    public sealed class FanTestSession
    {
        private readonly FanHardware _hardware;
        private int[] _channels = new int[0];

        public FanTestSession(FanHardware hardware)
        {
            _hardware = hardware;
        }

        public bool IsActive { get; private set; }
        public double Duty { get; private set; }
        public DateTime EndsAtUtc { get; private set; }

        public int RemainingSeconds
        {
            get
            {
                if (!IsActive)
                    return 0;
                double remaining = (EndsAtUtc - DateTime.UtcNow).TotalSeconds;
                return remaining <= 0 ? 0 : (int)Math.Ceiling(remaining);
            }
        }

        public int[] Channels
        {
            get { return (int[])_channels.Clone(); }
        }

        public void Start(int[] channels, double duty, int durationSeconds)
        {
            if (_hardware == null || !_hardware.CanControl)
                throw new InvalidOperationException(_hardware == null ? "硬件尚未就绪。" : _hardware.StatusMessage);
            if (IsActive)
                throw new InvalidOperationException("风扇测试已在进行中，请先停止当前测试。");
            if (double.IsNaN(duty) || duty < 0 || duty > 100)
                throw new ArgumentOutOfRangeException("duty", "测试占空比必须在 0 到 100% 之间。");
            if (durationSeconds < 5 || durationSeconds > 120)
                throw new ArgumentOutOfRangeException("durationSeconds", "测试时长必须在 5 到 120 秒之间。");

            int[] normalized = FanPolicy.NormalizeChannels(channels).ToArray();
            _hardware.SetFanDuty(normalized, duty);
            _channels = normalized;
            Duty = duty;
            EndsAtUtc = DateTime.UtcNow.AddSeconds(durationSeconds);
            IsActive = true;
        }

        public bool ExpireIfDue()
        {
            if (!IsActive || DateTime.UtcNow < EndsAtUtc)
                return false;
            Stop();
            return true;
        }

        public void Stop()
        {
            int[] channels = _channels;
            IsActive = false;
            _channels = new int[0];
            Duty = 0;
            EndsAtUtc = DateTime.MinValue;
            if (channels.Length == 0)
                return;
            if (_hardware != null && _hardware.CanControl)
                _hardware.RestoreFanDefaults(channels);
        }
    }
}
