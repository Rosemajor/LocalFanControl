using System;
using System.Runtime.InteropServices;

namespace LocalFanControl
{
    public sealed class SystemUsageSnapshot
    {
        public double? CpuPercent { get; set; }
        public ulong MemoryTotalBytes { get; set; }
        public ulong MemoryUsedBytes { get; set; }
        public double MemoryPercent { get; set; }
    }

    public sealed class SystemUsage
    {
        private FileTime _previousIdle;
        private FileTime _previousKernel;
        private FileTime _previousUser;
        private bool _hasPrevious;

        public SystemUsageSnapshot Update()
        {
            FileTime idle;
            FileTime kernel;
            FileTime user;
            GetSystemTimes(out idle, out kernel, out user);
            double? cpu = null;
            if (_hasPrevious)
            {
                long idleDelta = ToLong(idle) - ToLong(_previousIdle);
                long kernelDelta = ToLong(kernel) - ToLong(_previousKernel);
                long userDelta = ToLong(user) - ToLong(_previousUser);
                cpu = CalculateCpuPercent(idleDelta, kernelDelta, userDelta);
            }
            _previousIdle = idle;
            _previousKernel = kernel;
            _previousUser = user;
            _hasPrevious = true;

            var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            if (!GlobalMemoryStatusEx(out status))
                throw new InvalidOperationException("读取系统内存失败。");

            return new SystemUsageSnapshot
            {
                CpuPercent = cpu,
                MemoryTotalBytes = status.TotalPhysical,
                MemoryUsedBytes = status.TotalPhysical - status.AvailablePhysical,
                MemoryPercent = CalculateMemoryPercent(status.TotalPhysical, status.AvailablePhysical)
            };
        }

        public static double CalculateCpuPercent(long idleDelta, long kernelDelta, long userDelta)
        {
            long total = kernelDelta + userDelta;
            if (total <= 0 || idleDelta < 0 || idleDelta > total)
                return 0;
            return Math.Max(0, Math.Min(100, (total - idleDelta) * 100.0 / total));
        }

        public static double CalculateMemoryPercent(ulong total, ulong available)
        {
            if (total == 0 || available > total)
                return 0;
            return (total - available) * 100.0 / total;
        }

        private static long ToLong(FileTime value)
        {
            return ((long)value.High << 32) | (uint)value.Low;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FileTime
        {
            public uint Low;
            public uint High;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatusEx
        {
            public uint Length;
            public uint MemoryLoad;
            public ulong TotalPhysical;
            public ulong AvailablePhysical;
            public ulong TotalPageFile;
            public ulong AvailablePageFile;
            public ulong TotalVirtual;
            public ulong AvailableVirtual;
            public ulong AvailableExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetSystemTimes(out FileTime idleTime, out FileTime kernelTime, out FileTime userTime);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(out MemoryStatusEx buffer);
    }
}
