using System;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;

namespace LocalFanControl
{
    public delegate object McpToolHandler(string name, Dictionary<string, object> arguments);

    public static class McpArgs
    {
        public static string GetString(Dictionary<string, object> args, string name, bool required)
        {
            object value;
            if (args == null || !args.TryGetValue(name, out value) || value == null)
            {
                if (required)
                    throw new ArgumentException("缺少参数：" + name);
                return null;
            }
            string text = Convert.ToString(value, CultureInfo.InvariantCulture);
            if (required && string.IsNullOrWhiteSpace(text))
                throw new ArgumentException("参数不能为空：" + name);
            return text;
        }

        public static double GetDouble(Dictionary<string, object> args, string name, bool required)
        {
            object value;
            if (args == null || !args.TryGetValue(name, out value) || value == null)
            {
                if (required)
                    throw new ArgumentException("缺少参数：" + name);
                return 0;
            }
            try
            {
                return Convert.ToDouble(value, CultureInfo.InvariantCulture);
            }
            catch (Exception)
            {
                throw new ArgumentException("参数 " + name + " 必须是数字。");
            }
        }

        public static int GetInt(Dictionary<string, object> args, string name, int fallback, bool required)
        {
            object value;
            if (args == null || !args.TryGetValue(name, out value) || value == null)
            {
                if (required)
                    throw new ArgumentException("缺少参数：" + name);
                return fallback;
            }
            try
            {
                double number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                if (Math.Abs(number - Math.Round(number)) > 0.0001)
                    throw new ArgumentException("参数 " + name + " 必须是整数。");
                return Convert.ToInt32(number, CultureInfo.InvariantCulture);
            }
            catch (ArgumentException)
            {
                throw;
            }
            catch (Exception)
            {
                throw new ArgumentException("参数 " + name + " 必须是整数。");
            }
        }

        public static int[] GetOptionalIntArray(Dictionary<string, object> args, string name)
        {
            object value;
            if (args == null || !args.TryGetValue(name, out value) || value == null)
                return null;
            object[] items = value as object[];
            if (items == null)
            {
                var list = value as System.Collections.ArrayList;
                if (list != null)
                    items = list.ToArray();
            }
            if (items == null)
                throw new ArgumentException("参数 " + name + " 必须是整数数组。");
            var result = new int[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                try
                {
                    double number = Convert.ToDouble(items[i], CultureInfo.InvariantCulture);
                    if (Math.Abs(number - Math.Round(number)) > 0.0001)
                        throw new ArgumentException("参数 " + name + " 只能包含整数。");
                    result[i] = Convert.ToInt32(number, CultureInfo.InvariantCulture);
                }
                catch (ArgumentException)
                {
                    throw;
                }
                catch (Exception)
                {
                    throw new ArgumentException("参数 " + name + " 只能包含整数。");
                }
            }
            return result;
        }
    }

    public static class McpProtocol
    {
        public const string ServerName = "local-fan-control";
        public const string ServerVersion = "1.3.0";
        private const string LatestProtocolVersion = "2025-06-18";
        private static readonly string[] SupportedProtocolVersions = { "2024-11-05", "2025-03-26", "2025-06-18" };
        private static readonly JavaScriptSerializer Serializer = CreateSerializer();

        private static JavaScriptSerializer CreateSerializer()
        {
            var serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            serializer.RecursionLimit = 100;
            return serializer;
        }

        public static string Handle(string requestJson, McpToolHandler toolHandler)
        {
            object id = null;
            bool hasId = false;
            try
            {
                var request = Serializer.DeserializeObject(requestJson) as Dictionary<string, object>;
                if (request == null)
                    return Serialize(ErrorResponse(null, false, -32700, "Parse error：请求必须是 JSON 对象。"));

                if (request.ContainsKey("id"))
                {
                    hasId = true;
                    id = request["id"];
                }
                object methodValue;
                string method = request.TryGetValue("method", out methodValue) && methodValue != null
                    ? Convert.ToString(methodValue, CultureInfo.InvariantCulture)
                    : null;
                if (string.IsNullOrEmpty(method))
                    return Serialize(ErrorResponse(id, hasId, -32600, "Invalid Request：缺少 method。"));

                object parametersValue;
                var parameters = request.TryGetValue("params", out parametersValue)
                    ? parametersValue as Dictionary<string, object>
                    : null;

                if (!hasId)
                    return null;

                switch (method)
                {
                    case "initialize":
                        return Serialize(SuccessResponse(id, HandleInitialize(parameters)));
                    case "ping":
                        return Serialize(SuccessResponse(id, new Dictionary<string, object>()));
                    case "tools/list":
                        return Serialize(SuccessResponse(id, new Dictionary<string, object> { { "tools", BuildToolDefinitions() } }));
                    case "tools/call":
                        return Serialize(SuccessResponse(id, HandleToolCall(parameters, toolHandler)));
                    default:
                        return Serialize(ErrorResponse(id, true, -32601, "Method not found：" + method));
                }
            }
            catch (Exception ex)
            {
                if (hasId)
                    return Serialize(ErrorResponse(id, true, -32603, "Internal error：" + ex.Message));
                return Serialize(ErrorResponse(null, false, -32700, "Parse error：" + ex.Message));
            }
        }

        public static string CreateTransportError(string requestJson, string message)
        {
            object id = null;
            bool hasId = false;
            try
            {
                var request = Serializer.DeserializeObject(requestJson) as Dictionary<string, object>;
                if (request != null && request.ContainsKey("id"))
                {
                    hasId = true;
                    id = request["id"];
                }
            }
            catch
            {
                return Serialize(ErrorResponse(null, false, -32700, "Parse error：" + message));
            }
            if (!hasId)
                return null;
            return Serialize(ErrorResponse(id, true, -32000, message));
        }

        public static string Serialize(object value)
        {
            return Serializer.Serialize(value);
        }

        public static List<Dictionary<string, object>> BuildToolDefinitions()
        {
            var channelSchema = new Dictionary<string, object>
            {
                { "type", "array" },
                { "items", new Dictionary<string, object> { { "type", "integer" }, { "enum", new[] { 0, 2, 3 } } } },
                { "minItems", 1 },
                { "uniqueItems", true },
                { "description", "机箱风扇通道：0=Chassis Fan 1，2=Chassis Fan 2，3=Chassis Fan 3。CPU/CPU OPT/AIO/显卡风扇受保护，不可写入。" }
            };

            var tools = new List<Dictionary<string, object>>
            {
                Tool("get_status", "读取当前温度源、全部风扇转速/占空比、温控状态、测试状态以及 CPU/内存/显存占用。",
                    new Dictionary<string, object>(), new string[0], true),
                Tool("identify_fans", "手动重新识别全部风扇与温度传感器；返回主板 7 路风扇通道、显卡风扇及所有温度源。温控或测试运行中不可重新识别。",
                    new Dictionary<string, object>(), new string[0], true),
                Tool("list_temperature_sources", "列出所有可用温度源（包括显卡 GPU Core、GPU Memory Junction、CPU、主板传感器）及当前选择。",
                    new Dictionary<string, object>(), new string[0], true),
                Tool("set_temperature_source", "选择温控使用的温度源。sourceId 来自 list_temperature_sources 的 id 字段。",
                    new Dictionary<string, object>
                    {
                        { "sourceId", new Dictionary<string, object> { { "type", "string" }, { "description", "温度源唯一标识（LHM sensor identifier）。" } } }
                    }, new[] { "sourceId" }, false),
                Tool("set_control_mode", "设置温控方式：curve=温度曲线，fixed=固定占空比。固定模式需同时给出 duty（0-100）。",
                    new Dictionary<string, object>
                    {
                        { "mode", new Dictionary<string, object> { { "type", "string" }, { "enum", new[] { "curve", "fixed" } } } },
                        { "duty", new Dictionary<string, object> { { "type", "number" }, { "minimum", 0 }, { "maximum", 100 }, { "description", "fixed 模式的固定占空比，curve 模式可省略。" } } }
                    }, new[] { "mode" }, false),
                Tool("set_curve", "设置温度曲线，格式为“温度:占空比”节点，以空格分隔，例如 30:30 45:40 55:50 65:70 75:90 85:100。温度必须严格递增。",
                    new Dictionary<string, object>
                    {
                        { "curve", new Dictionary<string, object> { { "type", "string" }, { "description", "温度:占空比 节点列表。" } } }
                    }, new[] { "curve" }, false),
                Tool("set_fan_selection", "设置参与温控和界面测试的机箱风扇通道。仅允许 0、2、3 的非空子集；温控或测试运行中不可修改。",
                    new Dictionary<string, object> { { "channels", channelSchema } }, new[] { "channels" }, false),
                Tool("update_settings", "更新降温滞回、刷新间隔或安全占空比。",
                    new Dictionary<string, object>
                    {
                        { "hysteresis", new Dictionary<string, object> { { "type", "number" }, { "minimum", 0 }, { "maximum", 15 }, { "description", "降温滞回（°C）。" } } },
                        { "intervalSeconds", new Dictionary<string, object> { { "type", "integer" }, { "minimum", 1 }, { "maximum", 30 } } },
                        { "failsafeDuty", new Dictionary<string, object> { { "type", "number" }, { "minimum", 30 }, { "maximum", 100 } } }
                    }, new string[0], false),
                Tool("start_control", "按当前设置启动温控。启动时先写安全占空比，再按温度源计算目标；传感器失败会保持安全占空比。",
                    new Dictionary<string, object>(), new string[0], false),
                Tool("stop_control", "停止温控并将已选机箱风扇交还 BIOS 自动模式。",
                    new Dictionary<string, object>(), new string[0], false),
                Tool("test_fans", "对选定机箱风扇执行定时占空比测试，时间到自动交还 BIOS。测试前需停止温控；不影响未选风扇和受保护通道。",
                    new Dictionary<string, object>
                    {
                        { "duty", new Dictionary<string, object> { { "type", "number" }, { "minimum", 0 }, { "maximum", 100 }, { "description", "测试占空比（%）。" } } },
                        { "durationSeconds", new Dictionary<string, object> { { "type", "integer" }, { "minimum", 5 }, { "maximum", 120 }, { "description", "测试秒数，默认 20。" } } },
                        { "channels", channelSchema }
                    }, new[] { "duty" }, false),
                Tool("stop_test", "停止风扇测试并将测试通道交还 BIOS 自动模式。",
                    new Dictionary<string, object>(), new string[0], false),
                Tool("restore_bios", "停止温控和测试，将全部三路可控制机箱风扇交还 BIOS 自动模式。",
                    new Dictionary<string, object>(), new string[0], false)
            };
            return tools;
        }

        private static Dictionary<string, object> Tool(string name, string description, Dictionary<string, object> properties, string[] required, bool readOnly)
        {
            return new Dictionary<string, object>
            {
                { "name", name },
                { "description", description },
                { "inputSchema", new Dictionary<string, object>
                    {
                        { "type", "object" },
                        { "properties", properties },
                        { "required", required },
                        { "additionalProperties", false }
                    }
                },
                { "annotations", new Dictionary<string, object>
                    {
                        { "title", name },
                        { "readOnlyHint", readOnly },
                        { "destructiveHint", false },
                        { "idempotentHint", false },
                        { "openWorldHint", false }
                    }
                }
            };
        }

        private static Dictionary<string, object> HandleInitialize(Dictionary<string, object> parameters)
        {
            string requested = null;
            if (parameters != null && parameters.ContainsKey("protocolVersion") && parameters["protocolVersion"] != null)
                requested = Convert.ToString(parameters["protocolVersion"], CultureInfo.InvariantCulture);
            string protocol = LatestProtocolVersion;
            if (!string.IsNullOrEmpty(requested) && Array.IndexOf(SupportedProtocolVersions, requested) >= 0)
                protocol = requested;

            return new Dictionary<string, object>
            {
                { "protocolVersion", protocol },
                { "capabilities", new Dictionary<string, object>
                    {
                        { "tools", new Dictionary<string, object> { { "listChanged", false } } }
                    }
                },
                { "serverInfo", new Dictionary<string, object>
                    {
                        { "name", ServerName },
                        { "title", "本机风扇控制" },
                        { "version", ServerVersion }
                    }
                },
                { "instructions", "本机 Windows 机箱风扇控制（ASUS TUF B650M-PLUS WIFI / NCT6799D）。只有 Chassis Fan 1/2/3（通道 0/2/3）可写入；CPU Fan、CPU OPT、AIO Pump、显卡风扇与预留通道均为只读。写入类操作前建议先 get_status 查看状态。风扇控制界面需保持运行。" }
            };
        }

        private static Dictionary<string, object> HandleToolCall(Dictionary<string, object> parameters, McpToolHandler toolHandler)
        {
            string name = null;
            if (parameters != null && parameters.ContainsKey("name") && parameters["name"] != null)
                name = Convert.ToString(parameters["name"], CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(name))
                return ToolError("缺少工具名称。");

            bool exists = false;
            foreach (Dictionary<string, object> tool in BuildToolDefinitions())
            {
                if (string.Equals((string)tool["name"], name, StringComparison.Ordinal))
                {
                    exists = true;
                    break;
                }
            }
            if (!exists)
                return ToolError("未知工具：" + name);

            Dictionary<string, object> arguments = null;
            if (parameters != null && parameters.ContainsKey("arguments") && parameters["arguments"] != null)
                arguments = parameters["arguments"] as Dictionary<string, object>;
            try
            {
                if (toolHandler == null)
                    throw new InvalidOperationException("当前环境未配置工具处理器。");
                object result = toolHandler(name, arguments ?? new Dictionary<string, object>());
                string text = Serialize(result);
                var response = new Dictionary<string, object>
                {
                    { "content", new List<Dictionary<string, object>>
                        {
                            new Dictionary<string, object> { { "type", "text" }, { "text", text } }
                        }
                    }
                };
                var structured = result as Dictionary<string, object>;
                if (structured != null)
                    response["structuredContent"] = structured;
                return response;
            }
            catch (Exception ex)
            {
                return ToolError(ex.Message);
            }
        }

        private static Dictionary<string, object> ToolError(string message)
        {
            return new Dictionary<string, object>
            {
                { "content", new List<Dictionary<string, object>>
                    {
                        new Dictionary<string, object> { { "type", "text" }, { "text", message } }
                    }
                },
                { "isError", true }
            };
        }

        private static Dictionary<string, object> SuccessResponse(object id, object result)
        {
            return new Dictionary<string, object>
            {
                { "jsonrpc", "2.0" },
                { "id", id },
                { "result", result }
            };
        }

        private static Dictionary<string, object> ErrorResponse(object id, bool hasId, int code, string message)
        {
            return new Dictionary<string, object>
            {
                { "jsonrpc", "2.0" },
                { "id", hasId ? id : null },
                { "error", new Dictionary<string, object> { { "code", code }, { "message", message } } }
            };
        }
    }
}
