using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using LocalFanControl;
using LibreHardwareMonitor.Hardware;

internal static class HardwareSmoke
{
    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        FanHardware hardware = null;
        try
        {
            hardware = new FanHardware();
            hardware.Open();
            HardwareSnapshot snapshot = hardware.Update();
            Assert(hardware.CanControl, hardware.StatusMessage);
            Console.WriteLine("主板=" + snapshot.Motherboard + "；芯片=" + snapshot.Chip + "；显卡=" + snapshot.GpuName);

            hardware.Rescan();
            snapshot = hardware.Update();
            Assert(hardware.CanControl, "重新识别后写入校验失败：" + hardware.StatusMessage);
            Assert(snapshot.Fans.Count >= 7, "重新识别后主板风扇通道数量不足：" + snapshot.Fans.Count);
            List<FanReading> controllable = snapshot.Fans.Where(f => f.Controllable).ToList();
            Assert(controllable.Count == 3, "可控制机箱风扇数量不是 3：" + controllable.Count);
            Assert(controllable.All(f => f.Channel == 0 || f.Channel == 2 || f.Channel == 3), "出现了非机箱可控通道");
            Assert(snapshot.Fans.Any(f => f.Name == "CPU Fan" && !f.Controllable), "未识别到 CPU Fan");
            Assert(snapshot.Fans.Any(f => f.Name == "CPU OPT" && !f.Controllable), "未识别到 CPU OPT");
            Assert(snapshot.Fans.Any(f => f.Name == "AIO Pump" && !f.Controllable), "未识别到 AIO Pump");
            Assert(snapshot.Fans.Any(f => f.Group == "显卡" && !f.Controllable), "未识别到显卡风扇");
            Console.WriteLine("识别风扇共 " + snapshot.Fans.Count + " 路：");
            foreach (FanReading fan in snapshot.Fans)
                Console.WriteLine("  " + fan.Name + " [" + fan.Group + "] channel=" + (fan.Channel.HasValue ? fan.Channel.Value.ToString() : "-") + " controllable=" + fan.Controllable + " rpm=" + Math.Round(fan.Rpm) + " duty=" + (fan.Duty.HasValue ? fan.Duty.Value.ToString("0.0") + "%" : "--") + " mode=" + fan.Mode);

            TemperatureReading core = snapshot.Temperatures.FirstOrDefault(t => t.DisplayName.Contains("GPU Core"));
            Assert(core != null && core.Value.HasValue, "未识别到 NVIDIA GPU Core 温度");
            TemperatureReading memory = snapshot.Temperatures.FirstOrDefault(t => t.DisplayName.Contains("GPU Memory Junction"));
            Assert(memory != null && memory.Value.HasValue, "未识别到 GPU Memory Junction 温度");
            Assert(snapshot.DefaultTemperatureSourceId == core.Id, "默认温度源不是 GPU Core");
            Assert(snapshot.FindTemperature(snapshot.DefaultTemperatureSourceId) != null, "默认温度源无法按 ID 查找");
            Console.WriteLine("温度源共 " + snapshot.Temperatures.Count + " 个；默认=" + snapshot.FindTemperature(snapshot.DefaultTemperatureSourceId).DisplayName + " (" + core.Value.Value.ToString("0.0") + "°C)，Memory Junction=" + memory.Value.Value.ToString("0.0") + "°C");
            Console.WriteLine("CPU=" + (snapshot.CpuPercent.HasValue ? snapshot.CpuPercent.Value.ToString("0.0") + "%" : "--") + "，内存=" + (snapshot.MemoryUsedBytes / 1024.0 / 1024.0 / 1024.0).ToString("0.0") + "GB，显存=" + (snapshot.GpuMemoryUsedBytes / 1024.0 / 1024.0 / 1024.0).ToString("0.0") + "/" + (snapshot.GpuMemoryTotalBytes / 1024.0 / 1024.0 / 1024.0).ToString("0.0") + "GB");

            List<ControlState> before = hardware.GetControlStates();
            try
            {
                hardware.SetFanDuty(new[] { 1 }, 70);
                throw new Exception("CPU Fan (channel 1) 写入应被拒绝");
            }
            catch (ArgumentException)
            {
            }
            try
            {
                hardware.SetFanDuty(new[] { 0, 6 }, 70);
                throw new Exception("包含 AIO Pump (channel 6) 的写入应被拒绝");
            }
            catch (ArgumentException)
            {
            }
            List<ControlState> afterRejected = hardware.GetControlStates();
            AssertProtectedStatesUnchanged(before, afterRejected, "拒绝写入后");

            hardware.SetChassisDuty(70);
            snapshot = hardware.Update();
            List<FanReading> written = snapshot.Fans.Where(f => f.Controllable).ToList();
            foreach (FanReading fan in written)
            {
                Assert(fan.Mode == ControlMode.Software, fan.Name + " 未进入软件模式");
                Assert(fan.Duty.HasValue && Math.Abs(fan.Duty.Value - 70) <= 3, fan.Name + " 占空比未写到 70%");
            }
            foreach (FanReading fan in snapshot.Fans.Where(f => !f.Controllable && f.Mode != ControlMode.Undefined))
                Assert(fan.Mode == ControlMode.Default, "受保护通道被写入：" + fan.Name);
            Console.WriteLine("[通过] 三路机箱 70% 写入，受保护通道保持默认。");

            hardware.RestoreChassisDefaults();
            snapshot = hardware.Update();
            foreach (FanReading fan in snapshot.Fans.Where(f => f.Controllable))
                Assert(fan.Mode == ControlMode.Default, fan.Name + " 未恢复默认模式");

            hardware.SetFanDuty(new[] { 2 }, 65);
            snapshot = hardware.Update();
            foreach (FanReading fan in snapshot.Fans.Where(f => f.Controllable))
            {
                if (fan.Channel == 2)
                {
                    Assert(fan.Mode == ControlMode.Software, "Chassis Fan 2 单路测试未进入软件模式");
                    Assert(fan.Duty.HasValue && Math.Abs(fan.Duty.Value - 65) <= 3, "Chassis Fan 2 单路占空比不是 65%");
                }
                else
                {
                    Assert(fan.Mode == ControlMode.Default, "单路测试误写了 " + fan.Name);
                }
            }
            Console.WriteLine("[通过] 仅通道 2 单路 65% 写入，通道 0/3 保持 BIOS 默认。");

            hardware.RestoreChassisDefaults();
            snapshot = hardware.Update();
            List<ControlState> after = hardware.GetControlStates();
            foreach (FanReading fan in snapshot.Fans.Where(f => f.Controllable))
                Assert(fan.Mode == ControlMode.Default, fan.Name + " 最终未恢复默认模式");
            AssertProtectedStatesUnchanged(before, after, "最终恢复后");
            Console.WriteLine("[通过] 全部恢复 BIOS，CPU / CPU OPT / 预留通道 / AIO Pump 模式与占空比保持不变。");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[失败] " + ex);
            return 1;
        }
        finally
        {
            if (hardware != null)
            {
                try
                {
                    hardware.RestoreChassisDefaults();
                }
                catch
                {
                }
                hardware.Dispose();
            }
        }
    }

    private static void AssertProtectedStatesUnchanged(List<ControlState> before, List<ControlState> after, string stage)
    {
        foreach (ControlState state in before)
        {
            if (state.Index == 0 || state.Index == 2 || state.Index == 3)
                continue;
            ControlState restored = after.FirstOrDefault(s => s.Identifier == state.Identifier);
            Assert(restored != null, stage + "受保护通道消失：" + state.Identifier);
            Assert(restored.Mode == state.Mode, stage + "受保护通道模式被改变：" + state.Identifier);
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }
}
