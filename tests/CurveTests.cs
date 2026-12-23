using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using LocalFanControl;

internal static class CurveTests
{
    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        int failures = 0;
        Run("解析与格式化", () =>
        {
            List<CurvePoint> points = CurveMath.Parse("30:30 45:40 55:50 65:70 75:90 85:100");
            Assert(points.Count == 6, "节点数量不正确");
            Assert(CurveMath.Parse(CurveMath.Format(points)).Count == 6, "格式化往返失败");
        }, ref failures);
        Run("线性插值与端点", () =>
        {
            List<CurvePoint> points = CurveMath.Parse("30:30 50:50 70:90");
            Near(CurveMath.DutyForTemperature(points, 40), 40, "40°C 插值");
            Near(CurveMath.DutyForTemperature(points, 20), 30, "低温端点");
            Near(CurveMath.DutyForTemperature(points, 90), 90, "高温端点");
        }, ref failures);
        Run("非法曲线拒绝", () =>
        {
            Throws(() => CurveMath.Parse("30:30"), "单节点");
            Throws(() => CurveMath.Parse("50:30 40:40"), "温度倒序");
            Throws(() => CurveMath.Parse("30:101 50:80"), "占空比越界");
            Throws(() => CurveMath.Parse("30:30, bad"), "非法格式");
            Throws(() => CurveMath.Parse("NaN:30 50:60"), "NaN 温度");
            Throws(() => CurveMath.Parse("30:NaN 50:60"), "NaN 占空比");
        }, ref failures);
        Run("滞回决策", () =>
        {
            Assert(CurveMath.ShouldApplyDuty(80, 60, 70, 65, 3), "升温应立即响应");
            Assert(!CurveMath.ShouldApplyDuty(40, 60, 63, 65, 3), "轻微降温不应立即降档");
            Assert(CurveMath.ShouldApplyDuty(40, 60, 62, 65, 3), "降温超过滞回应降档");
        }, ref failures);
        Run("CPU 与内存使用率计算", () =>
        {
            Near(SystemUsage.CalculateCpuPercent(250, 500, 500), 75, "CPU 使用率");
            Near(SystemUsage.CalculateCpuPercent(0, 0, 0), 0, "CPU 零采样");
            Near(SystemUsage.CalculateMemoryPercent(1024, 256), 75, "内存使用率");
            Near(SystemUsage.CalculateMemoryPercent(0, 0), 0, "内存零容量");
        }, ref failures);
        Run("风扇通道策略", () =>
        {
            Assert(FanPolicy.IsControllableChannel(0), "Chassis Fan 1 应可控制");
            Assert(FanPolicy.IsControllableChannel(2), "Chassis Fan 2 应可控制");
            Assert(FanPolicy.IsControllableChannel(3), "Chassis Fan 3 应可控制");
            Assert(!FanPolicy.IsControllableChannel(1), "CPU Fan 必须受保护");
            Assert(!FanPolicy.IsControllableChannel(4), "CPU OPT 必须受保护");
            Assert(!FanPolicy.IsControllableChannel(5), "预留通道必须受保护");
            Assert(!FanPolicy.IsControllableChannel(6), "AIO Pump 必须受保护");
            List<int> normalized = FanPolicy.NormalizeChannels(new[] { 3, 0, 3, 2 });
            Assert(normalized.Count == 3 && normalized[0] == 0 && normalized[1] == 2 && normalized[2] == 3, "通道未去重排序");
            Throws(() => FanPolicy.NormalizeChannels(new[] { 0, 1 }), "包含 CPU Fan");
            Throws(() => FanPolicy.NormalizeChannels(new[] { 6 }), "包含 AIO Pump");
            Throws(() => FanPolicy.NormalizeChannels(new int[0]), "空通道列表");
            Assert(FanPolicy.FormatChannelList(new[] { 3, 2, 3, 0 }) == "0,2,3", "通道格式化不正确");
            List<int> parsed = FanPolicy.ParseChannelList("3,1,6,3,2");
            Assert(parsed.Count == 2 && parsed[0] == 2 && parsed[1] == 3, "通道解析未过滤受保护通道");
        }, ref failures);
        Run("配置保存与加载", () =>
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-config.xml");
            try
            {
                var config = new AppConfig
                {
                    Curve = CurveMath.Parse("25:20 60:70 90:100"),
                    Hysteresis = 4,
                    IntervalSeconds = 3,
                    FailsafeDuty = 75,
                    AutoStart = false,
                    AutoControl = true,
                    TemperatureSource = "/nvidiagpu/0/temperature/1",
                    Strategy = ControlStrategy.FixedDuty,
                    FixedDuty = 42,
                    EnabledChannels = new List<int> { 2, 3 },
                    McpEnabled = false,
                    McpPort = 9876
                };
                config.Save(path);
                AppConfig loaded = AppConfig.Load(path);
                Assert(loaded.Curve.Count == 3, "曲线节点未保存");
                Near(loaded.Hysteresis, 4, "滞回");
                Assert(loaded.IntervalSeconds == 3, "间隔");
                Near(loaded.FailsafeDuty, 75, "安全占空比");
                Assert(loaded.AutoControl, "自动温控标记");
                Assert(loaded.TemperatureSource == "/nvidiagpu/0/temperature/1", "温度源未保存");
                Assert(loaded.Strategy == ControlStrategy.FixedDuty, "控制方式未保存");
                Near(loaded.FixedDuty, 42, "固定占空比");
                Assert(loaded.EnabledChannels.Count == 2 && loaded.EnabledChannels[0] == 2 && loaded.EnabledChannels[1] == 3, "参与通道未保存");
                Assert(!loaded.McpEnabled, "MCP 开关未保存");
                Assert(loaded.McpPort == 9876, "MCP 端口未保存");
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
        }, ref failures);
        Run("旧版配置兼容", () =>
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-v1-config.xml");
            try
            {
                File.WriteAllText(path,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?><config><version>1</version><curve>35:30 70:70 90:100</curve><hysteresis>5</hysteresis><intervalSeconds>3</intervalSeconds><failsafeDuty>80</failsafeDuty><autoStart>0</autoStart><autoControl>0</autoControl></config>",
                    Encoding.UTF8);
                AppConfig loaded = AppConfig.Load(path);
                Assert(loaded.Curve.Count == 3, "旧版曲线未加载");
                Near(loaded.Hysteresis, 5, "旧版滞回");
                Assert(loaded.EnabledChannels.Count == 3, "旧版配置应默认启用三路机箱风扇");
                Assert(loaded.Strategy == ControlStrategy.Curve, "旧版配置默认策略应为温度曲线");
                Assert(loaded.McpEnabled, "旧版配置默认应启用 MCP");
                Assert(loaded.McpPort == 18765, "旧版配置默认 MCP 端口");
                Assert(loaded.TemperatureSource == "", "旧版配置温度源应为空待识别");
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
        }, ref failures);
        Run("非法配置值拒绝", () =>
        {
            var badChannels = new AppConfig { EnabledChannels = new List<int> { 0, 1 } };
            Throws(() => badChannels.Validate(), "配置包含 CPU Fan");
            var badPort = new AppConfig { McpPort = 80 };
            Throws(() => badPort.Validate(), "配置包含低端口");
            var badSource = new AppConfig { TemperatureSource = "a\nb" };
            Throws(() => badSource.Validate(), "配置温度源含换行");
            var badFixed = new AppConfig { FixedDuty = 101 };
            Throws(() => badFixed.Validate(), "配置固定占空比越界");
        }, ref failures);
        Run("温度源查找", () =>
        {
            var snapshot = new HardwareSnapshot();
            snapshot.Temperatures.Add(new TemperatureReading { Id = "a", DisplayName = "显卡 · GPU Core", Value = 41.5 });
            snapshot.Temperatures.Add(new TemperatureReading { Id = "b", DisplayName = "显卡 · GPU Memory Junction", Value = 62 });
            Assert(snapshot.FindTemperature("b") != null && snapshot.FindTemperature("b").Id == "b", "按 ID 查找失败");
            Assert(snapshot.FindTemperature("missing") == null, "未知温度源应返回 null");
            Assert(snapshot.FindTemperature(null) == null, "空 ID 应返回 null");
        }, ref failures);
        Run("MCP 协议 initialize 与工具列表", () =>
        {
            string init = McpProtocol.Handle("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-03-26\",\"capabilities\":{},\"clientInfo\":{\"name\":\"test\",\"version\":\"1\"}}}", DummyHandler);
            Assert(init.Contains("\"id\":1"), "initialize 未回显 id");
            Assert(init.Contains("2025-03-26"), "initialize 未回显支持的协议版本");
            Assert(init.Contains("local-fan-control"), "initialize 未返回服务名");
            Assert(init.Contains("tools"), "initialize 未声明 tools 能力");
            string ping = McpProtocol.Handle("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"ping\"}", DummyHandler);
            Assert(ping.Contains("\"result\":{}"), "ping 响应错误");
            string list = McpProtocol.Handle("{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/list\"}", DummyHandler);
            Assert(list.Contains("get_status") && list.Contains("identify_fans") && list.Contains("test_fans") && list.Contains("restore_bios"), "工具列表不完整");
            Assert(list.Contains("set_temperature_source") && list.Contains("set_control_mode") && list.Contains("set_fan_selection"), "缺少配置类工具");
            Assert(McpProtocol.BuildToolDefinitions().Count == 13, "工具数量应为 13");
            Assert(McpProtocol.Handle("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}", DummyHandler) == null, "无 id 通知应返回 null");
        }, ref failures);
        Run("MCP 工具调用与错误", () =>
        {
            string ok = McpProtocol.Handle("{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/call\",\"params\":{\"name\":\"get_status\",\"arguments\":{}}}", DummyHandler);
            Assert(ok.Contains("structuredContent") && ok.Contains("\"demo\":true"), "工具成功结果格式不正确");
            Assert(!ok.Contains("\"isError\":true"), "成功结果不应标记 isError");
            string toolError = McpProtocol.Handle("{\"jsonrpc\":\"2.0\",\"id\":5,\"method\":\"tools/call\",\"params\":{\"name\":\"fail\",\"arguments\":{}}}", DummyHandler);
            Assert(toolError.Contains("\"isError\":true"), "工具异常未按 isError 返回");
            string unknown = McpProtocol.Handle("{\"jsonrpc\":\"2.0\",\"id\":6,\"method\":\"tools/call\",\"params\":{\"name\":\"nope\",\"arguments\":{}}}", DummyHandler);
            Assert(unknown.Contains("\"isError\":true"), "未知工具未返回 isError");
            string unknownMethod = McpProtocol.Handle("{\"jsonrpc\":\"2.0\",\"id\":7,\"method\":\"nope\"}", DummyHandler);
            Assert(unknownMethod.Contains("-32601"), "未知方法错误码不正确");
            string parseError = McpProtocol.Handle("{bad json", DummyHandler);
            Assert(parseError.Contains("-32700"), "解析错误码不正确");
            string invalid = McpProtocol.Handle("{\"jsonrpc\":\"2.0\",\"id\":8}", DummyHandler);
            Assert(invalid.Contains("-32600"), "无效请求错误码不正确");
            string transport = McpProtocol.CreateTransportError("{\"jsonrpc\":\"2.0\",\"id\":9,\"method\":\"ping\"}", "未启动");
            Assert(transport.Contains("-32000") && transport.Contains("未启动"), "传输错误格式不正确");
            Assert(McpProtocol.CreateTransportError("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}", "未启动") == null, "通知不应返回传输错误");
        }, ref failures);
        Run("MCP HTTP 服务与 stdio 桥接", () =>
        {
            McpHttpServer server = new McpHttpServer(body => McpProtocol.Handle(body, DummyHandler), McpProtocol.ServerVersion);
            server.Start(0);
            try
            {
                Assert(server.IsRunning && server.Port > 0, "HTTP 服务未监听");
                string health = HttpGet("http://127.0.0.1:" + server.Port + "/health");
                Assert(health.Contains("\"status\":\"ok\"") && health.Contains("local-fan-control"), "health 响应不正确");
                string response = HttpPost(server.Url, "{\"jsonrpc\":\"2.0\",\"id\":10,\"method\":\"tools/call\",\"params\":{\"name\":\"get_status\",\"arguments\":{}}}");
                Assert(response.Contains("\"demo\":true"), "HTTP MCP 调用失败");

                var input = new StringReader(
                    "{\"jsonrpc\":\"2.0\",\"id\":11,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\"}}\n" +
                    "{\"jsonrpc\":\"2.0\",\"id\":12,\"method\":\"tools/call\",\"params\":{\"name\":\"get_status\",\"arguments\":{}}}\n");
                var output = new StringWriter();
                McpStdioBridge.Run(server.Port, input, output);
                string[] lines = output.ToString().Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                Assert(lines.Length == 2, "stdio 桥接输出行数不正确：" + lines.Length);
                Assert(lines[0].Contains("\"id\":11") && lines[1].Contains("\"demo\":true"), "stdio 桥接转发失败");
            }
            finally
            {
                server.Dispose();
            }
        }, ref failures);
        Run("stdio 桥接在界面未运行时的降级", () =>
        {
            int unusedPort;
            McpHttpServer temp = new McpHttpServer(body => "{}", "test");
            temp.Start(0);
            unusedPort = temp.Port;
            temp.Dispose();

            var input = new StringReader(
                "{\"jsonrpc\":\"2.0\",\"id\":20,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\"}}\n" +
                "{\"jsonrpc\":\"2.0\",\"id\":21,\"method\":\"tools/call\",\"params\":{\"name\":\"get_status\",\"arguments\":{}}}\n");
            var output = new StringWriter();
            McpStdioBridge.Run(unusedPort, input, output);
            string text = output.ToString();
            Assert(text.Contains("\"id\":20") && text.Contains("local-fan-control"), "离线 initialize 未响应");
            Assert(text.Contains("\"isError\":true") && text.Contains("LocalFanControl.exe"), "离线工具调用未提示启动界面");
        }, ref failures);

        Console.WriteLine(failures == 0 ? "[通过] 曲线、策略、配置、MCP 协议、HTTP 与 stdio 全部通过。" : "[失败] " + failures + " 项测试未通过。");
        return failures == 0 ? 0 : 1;
    }

    private static object DummyHandler(string name, Dictionary<string, object> args)
    {
        if (name == "get_status")
            return new Dictionary<string, object> { { "demo", true } };
        if (name == "fail")
            throw new InvalidOperationException("模拟失败");
        throw new InvalidOperationException("未知工具：" + name);
    }

    private static string HttpGet(string url)
    {
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.Method = "GET";
        request.Proxy = null;
        request.KeepAlive = false;
        request.Timeout = 5000;
        using (var response = (HttpWebResponse)request.GetResponse())
        using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
            return reader.ReadToEnd();
    }

    private static string HttpPost(string url, string body)
    {
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.Method = "POST";
        request.ContentType = "application/json; charset=utf-8";
        request.Proxy = null;
        request.KeepAlive = false;
        request.Timeout = 5000;
        byte[] payload = Encoding.UTF8.GetBytes(body);
        request.ContentLength = payload.Length;
        using (Stream stream = request.GetRequestStream())
            stream.Write(payload, 0, payload.Length);
        using (var response = (HttpWebResponse)request.GetResponse())
        using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
            return reader.ReadToEnd();
    }

    private static void Run(string name, Action action, ref int failures)
    {
        try
        {
            action();
            Console.WriteLine("[通过] " + name);
        }
        catch (Exception ex)
        {
            failures++;
            Console.WriteLine("[失败] " + name + "：" + ex.Message);
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }

    private static void Near(double actual, double expected, string message)
    {
        if (Math.Abs(actual - expected) > 0.001)
            throw new Exception(message + "：实际 " + actual + "，预期 " + expected);
    }

    private static void Throws(Action action, string message)
    {
        try
        {
            action();
        }
        catch (ArgumentException)
        {
            return;
        }
        throw new Exception("应当拒绝 " + message);
    }
}
