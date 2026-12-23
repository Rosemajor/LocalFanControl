using System;
using System.IO;
using System.Net;
using System.Text;

namespace LocalFanControl
{
    public static class McpStdioBridge
    {
        public static void Run(int port)
        {
            var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false), false, 4096);
            var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
            output.AutoFlush = true;
            output.NewLine = "\n";
            Run(port, input, output);
        }

        public static void Run(int port, TextReader input, TextWriter output)
        {
            string line;
            while ((line = input.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line))
                    continue;
                bool delivered;
                string remote = TryForward(line, port, out delivered);
                if (delivered)
                {
                    if (!string.IsNullOrEmpty(remote))
                    {
                        output.WriteLine(remote);
                    }
                    continue;
                }
                string local = McpProtocol.Handle(line, (name, arguments) =>
                {
                    throw new InvalidOperationException("本机风扇控制界面未运行，或 MCP 服务已被关闭。请先启动 LocalFanControl.exe，并确认 MCP 服务状态。");
                });
                if (!string.IsNullOrEmpty(local))
                    output.WriteLine(local);
            }
        }

        private static string TryForward(string line, int port, out bool delivered)
        {
            delivered = false;
            try
            {
                var request = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + "/mcp");
                request.Method = "POST";
                request.ContentType = "application/json; charset=utf-8";
                request.Accept = "application/json";
                request.Proxy = null;
                request.KeepAlive = false;
                request.Timeout = 60000;
                request.ReadWriteTimeout = 60000;
                request.ServicePoint.Expect100Continue = false;
                byte[] payload = Encoding.UTF8.GetBytes(line);
                request.ContentLength = payload.Length;
                using (Stream requestStream = request.GetRequestStream())
                    requestStream.Write(payload, 0, payload.Length);

                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    delivered = true;
                    int code = (int)response.StatusCode;
                    using (Stream responseStream = response.GetResponseStream())
                    {
                        if (responseStream == null)
                            return "";
                        using (var reader = new StreamReader(responseStream, Encoding.UTF8))
                        {
                            string body = reader.ReadToEnd();
                            if (code == 202 || string.IsNullOrWhiteSpace(body))
                                return "";
                            return body.Trim();
                        }
                    }
                }
            }
            catch
            {
                return null;
            }
        }
    }
}
