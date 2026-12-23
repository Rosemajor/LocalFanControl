using System;
using System.Collections.Generic;

namespace LocalFanControl
{
    public static class FanPolicy
    {
        public static readonly int[] ControllableChannels = { 0, 2, 3 };

        public static bool IsControllableChannel(int channel)
        {
            return Array.IndexOf(ControllableChannels, channel) >= 0;
        }

        public static List<int> NormalizeChannels(IEnumerable<int> channels)
        {
            if (channels == null)
                throw new ArgumentException("至少选择一个可控制的机箱风扇。");

            var result = new List<int>();
            foreach (int channel in channels)
            {
                if (!IsControllableChannel(channel))
                    throw new ArgumentException("通道 " + channel + " 不是可控制的机箱风扇通道（仅允许 0、2、3）。");
                if (!result.Contains(channel))
                    result.Add(channel);
            }
            if (result.Count == 0)
                throw new ArgumentException("至少选择一个可控制的机箱风扇。");
            result.Sort();
            return result;
        }

        public static List<int> ParseChannelList(string text)
        {
            var result = new List<int>();
            if (string.IsNullOrWhiteSpace(text))
                return result;
            string[] parts = text.Split(new[] { ',', ';', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string part in parts)
            {
                int channel;
                if (!int.TryParse(part.Trim(), out channel) || !IsControllableChannel(channel))
                    continue;
                if (!result.Contains(channel))
                    result.Add(channel);
            }
            result.Sort();
            return result;
        }

        public static string FormatChannelList(IEnumerable<int> channels)
        {
            var values = new List<int>();
            if (channels != null)
            {
                foreach (int channel in channels)
                {
                    if (!values.Contains(channel))
                        values.Add(channel);
                }
            }
            values.Sort();
            return string.Join(",", values);
        }
    }
}
