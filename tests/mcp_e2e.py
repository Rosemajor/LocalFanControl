import http.client
import json
import os
import time

# Live regression against the running GUI on the ASUS TUF B650M-PLUS WIFI / NCT6799D test machine.
# It briefly spins the chassis fans and restores BIOS/default config in finally.
PORT = int(os.environ.get("LOCAL_FAN_CONTROL_PORT", "18765"))
DEFAULT_CURVE = "30:30 45:40 55:50 65:70 75:90 85:100"
seq = 0


def raw_post(payload):
    conn = http.client.HTTPConnection("127.0.0.1", PORT, timeout=40)
    body = json.dumps(payload, ensure_ascii=False).encode("utf-8")
    conn.request("POST", "/mcp", body=body, headers={"Content-Type": "application/json; charset=utf-8"})
    resp = conn.getresponse()
    data = resp.read().decode("utf-8")
    conn.close()
    if resp.status != 200:
        raise AssertionError("HTTP %s: %s" % (resp.status, data))
    return json.loads(data)


def rpc(method, params=None):
    global seq
    seq += 1
    payload = {"jsonrpc": "2.0", "id": seq, "method": method}
    if params is not None:
        payload["params"] = params
    return raw_post(payload)


def call(name, args=None):
    resp = rpc("tools/call", {"name": name, "arguments": args or {}})
    if "error" in resp:
        raise AssertionError("JSON-RPC error: %s" % resp["error"])
    result = resp["result"]
    is_error = bool(result.get("isError"))
    data = result.get("structuredContent")
    if data is None and result.get("content"):
        try:
            data = json.loads(result["content"][0]["text"])
        except Exception:
            data = result["content"][0]["text"]
    return is_error, data, result


def ok(name, args=None):
    is_error, data, result = call(name, args)
    if is_error:
        raise AssertionError("%s 失败: %s" % (name, result.get("content")))
    return data


def expect_error(name, args, contains=None):
    is_error, data, result = call(name, args)
    if not is_error:
        raise AssertionError("%s 应报错但成功: %s" % (name, str(data)[:120]))
    text = json.dumps(result.get("content", []), ensure_ascii=False)
    if contains and contains not in text:
        raise AssertionError("%s 错误信息不含 '%s': %s" % (name, contains, text[:200]))
    print("[错误预期] %s -> %s" % (name, text[:90]))


def check(condition, message):
    if not condition:
        raise AssertionError(message)


def channel_fan(status, channel):
    for fan in status["fans"]:
        if fan.get("channel") == channel:
            return fan
    raise AssertionError("找不到通道 %s" % channel)


def main():
    init = rpc("initialize", {"protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "e2e", "version": "1"}})
    check(init["result"]["protocolVersion"] == "2025-06-18", "协议版本未回显")
    tools = rpc("tools/list")["result"]["tools"]
    check(len(tools) == 13, "工具数不是 13")

    base = ok("get_status")
    original_source = base["control"]["temperatureSourceId"]
    gpu_core_id = None
    memory_id = None
    for src in base["temperatureSources"]:
        if "GPU Core" in src["displayName"]:
            gpu_core_id = src["id"]
        if "GPU Memory Junction" in src["displayName"]:
            memory_id = src["id"]
    check(gpu_core_id and memory_id, "温度源缺少 GPU Core 或 GPU Memory Junction")
    print("[通过] initialize / tools/list(13) / 状态读取；当前温度源=" + str(base["control"]["temperatureSourceName"]))

    try:
        identified = ok("identify_fans")
        hw = identified["hardware"]
        check(hw["identifiedFans"] == 8 and hw["controllableFans"] == 3, "识别数量不正确")
        names = [f["name"] for f in identified["fans"]]
        for expected in ["Chassis Fan 1", "Chassis Fan 2", "Chassis Fan 3", "CPU Fan", "CPU OPT", "AIO Pump", "显卡风扇"]:
            check(expected in names, "缺少风扇：" + expected)
        print("[通过] identify_fans：8 路风扇、3 路可控、受保护通道齐全")

        sel = ok("set_fan_selection", {"channels": [0, 2]})
        check(sel["control"]["selectedChannels"] == [0, 2], "参与通道未切到 [0,2]")
        expect_error("set_fan_selection", {"channels": [0, 1]}, "通道 1")
        restored_sel = ok("set_fan_selection", {"channels": [0, 2, 3]})
        check(restored_sel["control"]["selectedChannels"] == [0, 2, 3], "参与通道未恢复")
        print("[通过] set_fan_selection 合法切换、受保护通道拒绝、恢复默认")

        curve = ok("set_curve", {"curve": "30:35 50:60 70:85 85:100"})
        check(curve["control"]["curve"] == "30:35 50:60 70:85 85:100", "曲线回传异常：" + curve["control"]["curve"])
        expect_error("set_curve", {"curve": "30:101 50:80"})
        expect_error("set_curve", {"curve": "50:30 40:40"})
        back_curve = ok("set_curve", {"curve": DEFAULT_CURVE})
        check(back_curve["control"]["curve"] == DEFAULT_CURVE, "默认曲线未恢复")
        print("[通过] set_curve 合法应用、非法曲线拒绝、默认曲线恢复")

        src = ok("set_temperature_source", {"sourceId": memory_id})
        check(src["control"]["temperatureSourceId"] == memory_id, "温度源未切到 Memory Junction")
        check("Memory Junction" in src["control"]["temperatureSourceName"], "温度源显示名不正确")
        expect_error("set_temperature_source", {"sourceId": "/missing/source"})
        back_src = ok("set_temperature_source", {"sourceId": gpu_core_id})
        check(back_src["control"]["temperatureSourceId"] == gpu_core_id, "温度源未恢复 GPU Core")
        print("[通过] set_temperature_source 在 11 个温度源间切换并可恢复")

        fixed = ok("set_control_mode", {"mode": "fixed", "duty": 35})
        check(fixed["control"]["mode"] == "fixed" and fixed["control"]["fixedDuty"] == 35, "固定模式未生效")
        expect_error("set_control_mode", {"mode": "fixed"})
        expect_error("set_control_mode", {"mode": "bad"})
        fixed50 = ok("set_control_mode", {"mode": "fixed", "duty": 50})
        check(fixed50["control"]["fixedDuty"] == 50, "固定占空比未恢复 50")
        curve_mode = ok("set_control_mode", {"mode": "curve"})
        check(curve_mode["control"]["mode"] == "curve" and curve_mode["control"]["fixedDuty"] == 50, "曲线模式或固定值恢复失败")
        print("[通过] set_control_mode 固定/曲线切换与非法参数拒绝")

        changed = ok("update_settings", {"hysteresis": 4, "intervalSeconds": 3, "failsafeDuty": 75})
        c = changed["control"]
        check(c["hysteresis"] == 4 and c["intervalSeconds"] == 3 and c["failsafeDuty"] == 75, "安全参数未更新")
        expect_error("update_settings", {"hysteresis": 99})
        expect_error("update_settings", {"failsafeDuty": 10})
        reverted = ok("update_settings", {"hysteresis": 3, "intervalSeconds": 2, "failsafeDuty": 70})
        c = reverted["control"]
        check(c["hysteresis"] == 3 and c["intervalSeconds"] == 2 and c["failsafeDuty"] == 70, "安全参数未恢复")
        print("[通过] update_settings 更新、越界拒绝并回滚、恢复默认")

        running = ok("start_control")
        check(running["control"]["running"] and running["control"]["targetDuty"] is not None, "温控未启动")
        for ch in [0, 2, 3]:
            fan = channel_fan(running, ch)
            check(fan["mode"] == "软件控制", "通道 %d 未进入软件控制：%s" % (ch, fan["mode"]))
            check(fan["selected"] and fan["duty"] is not None and fan["duty"] >= 0, "运行中通道 %d 占空比缺失" % ch)
        check(channel_fan(running, 1)["mode"] == "BIOS 自动", "CPU Fan 不应被控制")
        check(channel_fan(running, 6)["mode"] == "BIOS 自动", "AIO Pump 不应被控制")
        print("[通过] start_control：三路软件控制，targetDuty=%s，CPU/AIO 未受影响" % running["control"]["targetDuty"])

        expect_error("test_fans", {"channels": [2], "duty": 45, "durationSeconds": 3}, "温控")
        expect_error("identify_fans", {}, "温控")
        expect_error("set_fan_selection", {"channels": [0]}, "温控")
        source_while_running = ok("set_temperature_source", {"sourceId": memory_id})
        check(source_while_running["control"]["temperatureSourceId"] == memory_id and source_while_running["control"]["running"], "运行中切温度源失败")
        ok("set_temperature_source", {"sourceId": gpu_core_id})
        print("[通过] 运行中拒绝互斥操作，温度源切换即时生效")

        stopped = ok("stop_control")
        check(not stopped["control"]["running"], "温控未停止")
        for ch in [0, 2, 3]:
            fan = channel_fan(stopped, ch)
            check(fan["mode"] == "BIOS 自动", "停止后通道 %d 未交还 BIOS：%s" % (ch, fan["mode"]))
            check(fan["duty"] is None, "停止后通道 %d 仍显示残留占空比：%s" % (ch, fan["duty"]))
        print("[通过] stop_control：三路交还 BIOS 自动且占空比显示为空")

        testing = ok("test_fans", {"channels": [2], "duty": 40, "durationSeconds": 5})
        check(testing["test"]["active"] and testing["test"]["channels"] == [2], "单路测试未启动")
        check(channel_fan(testing, 2)["mode"] == "软件控制", "测试通道未进入软件控制")
        check(channel_fan(testing, 0)["mode"] == "BIOS 自动" and channel_fan(testing, 3)["mode"] == "BIOS 自动", "测试误写其他通道")
        expect_error("set_fan_selection", {"channels": [0]}, "测试")
        expect_error("identify_fans", {}, "测试")
        expect_error("start_control", {}, "测试")
        expect_error("test_fans", {"channels": [2], "duty": 150, "durationSeconds": 3})
        stopped_test = ok("stop_test")
        check(not stopped_test["test"]["active"], "stop_test 未结束测试")
        check(channel_fan(stopped_test, 2)["mode"] == "BIOS 自动" and channel_fan(stopped_test, 2)["duty"] is None, "停止测试后未交还 BIOS 或占空比残留")
        print("[通过] test_fans 单路测试、互斥拒绝、stop_test 恢复 BIOS")

        ok("test_fans", {"channels": [0, 2, 3], "duty": 50, "durationSeconds": 5})
        time.sleep(6.2)
        after_expire = ok("get_status")
        check(not after_expire["test"]["active"], "测试到期后未自动结束")
        for ch in [0, 2, 3]:
            fan = channel_fan(after_expire, ch)
            check(fan["mode"] == "BIOS 自动" and fan["duty"] is None, "测试到期后通道 %d 未恢复：mode=%s duty=%s" % (ch, fan["mode"], fan["duty"]))
        print("[通过] 测试定时到期自动恢复 BIOS，占空比显示为空")

        final = ok("restore_bios")
        check(not final["control"]["running"] and not final["test"]["active"], "最终未处于空闲状态")
        check(final["control"]["selectedChannels"] == [0, 2, 3], "最终参与通道不是默认 [0,2,3]")
        check(final["control"]["temperatureSourceId"] == gpu_core_id, "最终温度源不是 GPU Core")
        check(final["control"]["mode"] == "curve", "最终策略不是 curve")
        check(final["control"]["curve"] == DEFAULT_CURVE, "最终曲线不是默认曲线")
        check(final["control"]["fixedDuty"] == 50, "最终固定占空比不是 50")
        check(final["control"]["hysteresis"] == 3 and final["control"]["intervalSeconds"] == 2 and final["control"]["failsafeDuty"] == 70, "最终安全参数不是默认")
        print("[通过] 全部流程完成，最终配置回到默认状态")
    finally:
        try:
            ok("restore_bios")
            ok("stop_control")
            ok("stop_test")
            ok("set_curve", {"curve": DEFAULT_CURVE})
            ok("set_temperature_source", {"sourceId": original_source})
            ok("set_control_mode", {"mode": "fixed", "duty": 50})
            ok("set_control_mode", {"mode": "curve"})
            ok("set_fan_selection", {"channels": [0, 2, 3]})
            ok("update_settings", {"hysteresis": 3, "intervalSeconds": 2, "failsafeDuty": 70})
        except Exception as exc:
            print("[清理警告] " + str(exc))


if __name__ == "__main__":
    main()
