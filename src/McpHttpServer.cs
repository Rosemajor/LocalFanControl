using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LocalFanControl
{
    public sealed class McpHttpServer : IDisposable
    {
        private const int MaxHeaderBytes = 64 * 1024;
        private const int MaxBodyBytes = 1024 * 1024;
        private readonly Func<string, string> _handler;
        private readonly string _version;
        private TcpListener _listener;
        private CancellationTokenSource _cancellation;
        private Task _acceptTask;

        public McpHttpServer(Func<string, string> handler, string version)
        {
            _handler = handler;
            _version = version;
        }

        public bool IsRunning { get; private set; }
        public int Port { get; private set; }
        public string Url { get { return "http://127.0.0.1:" + Port + "/mcp"; } }

        public void Start(int port)
        {
            if (IsRunning)
                return;
            var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            _listener = listener;
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            _cancellation = new CancellationTokenSource();
            IsRunning = true;
            _acceptTask = Task.Run(() => AcceptLoop(listener, _cancellation.Token));
        }

        public void Dispose()
        {
            IsRunning = false;
            try
            {
                if (_cancellation != null)
                    _cancellation.Cancel();
            }
            catch
            {
            }
            try
            {
                if (_listener != null)
                    _listener.Stop();
            }
            catch
            {
            }
            try
            {
                if (_acceptTask != null)
                    _acceptTask.Wait(500);
            }
            catch
            {
            }
            _listener = null;
            _acceptTask = null;
            _cancellation = null;
        }

        private async Task AcceptLoop(TcpListener listener, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (SocketException)
                {
                    if (token.IsCancellationRequested)
                        break;
                    continue;
                }
                catch
                {
                    if (token.IsCancellationRequested)
                        break;
                    continue;
                }
                var ignored = Task.Run(() => HandleClient(client));
            }
        }

        private void HandleClient(TcpClient client)
        {
            try
            {
                client.ReceiveTimeout = 5000;
                client.SendTimeout = 10000;
                NetworkStream stream = client.GetStream();
                byte[] headerBuffer;
                int headerLength;
                int totalLength;
                int bodyOffset;
                if (!ReadHead(stream, out headerBuffer, out headerLength, out totalLength, out bodyOffset))
                {
                    WriteResponse(stream, 400, "Bad Request", "{\"error\":\"invalid request\"}");
                    return;
                }

                string headerText = Encoding.ASCII.GetString(headerBuffer, 0, headerLength);
                string[] lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.None);
                string[] requestLine = lines[0].Split(' ');
                if (requestLine.Length < 2)
                {
                    WriteResponse(stream, 400, "Bad Request", "{\"error\":\"invalid request line\"}");
                    return;
                }
                string method = requestLine[0];
                string path = requestLine[1];
                int query = path.IndexOf('?');
                if (query >= 0)
                    path = path.Substring(0, query);

                int contentLength = ReadContentLength(lines);
                if (contentLength < 0)
                {
                    WriteResponse(stream, 411, "Length Required", "{\"error\":\"Content-Length required\"}");
                    return;
                }
                if (contentLength > MaxBodyBytes)
                {
                    WriteResponse(stream, 413, "Payload Too Large", "{\"error\":\"request body too large\"}");
                    return;
                }

                var bodyStream = new MemoryStream();
                if (totalLength > bodyOffset)
                    bodyStream.Write(headerBuffer, bodyOffset, totalLength - bodyOffset);
                byte[] chunk = new byte[8192];
                while (bodyStream.Length < contentLength)
                {
                    int wanted = (int)Math.Min(chunk.Length, contentLength - bodyStream.Length);
                    int read = stream.Read(chunk, 0, wanted);
                    if (read <= 0)
                        break;
                    bodyStream.Write(chunk, 0, read);
                }
                if (bodyStream.Length < contentLength)
                {
                    WriteResponse(stream, 400, "Bad Request", "{\"error\":\"incomplete request body\"}");
                    return;
                }
                string body = Encoding.UTF8.GetString(bodyStream.GetBuffer(), 0, contentLength);

                if (method.Equals("GET", StringComparison.OrdinalIgnoreCase) && path == "/health")
                {
                    string health = "{\"status\":\"ok\",\"service\":\"" + McpProtocol.ServerName + "\",\"version\":\"" + _version + "\",\"mcp\":\"" + Url + "\"}";
                    WriteResponse(stream, 200, "OK", health);
                    return;
                }

                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase) || path != "/mcp")
                {
                    WriteResponse(stream, 404, "Not Found", "{\"error\":\"not found\"}");
                    return;
                }
                if (contentLength == 0)
                {
                    WriteResponse(stream, 400, "Bad Request", "{\"error\":\"empty request\"}");
                    return;
                }

                string response = _handler != null ? _handler(body) : null;
                if (string.IsNullOrEmpty(response))
                    WriteResponse(stream, 202, "Accepted", null);
                else
                    WriteResponse(stream, 200, "OK", response);
            }
            catch (Exception ex)
            {
                try
                {
                    WriteResponse(client.GetStream(), 500, "Internal Server Error", "{\"error\":\"" + Escape(ex.Message) + "\"}");
                }
                catch
                {
                }
            }
            finally
            {
                try
                {
                    client.Close();
                }
                catch
                {
                }
            }
        }

        private static bool ReadHead(NetworkStream stream, out byte[] buffer, out int headerLength, out int availableLength, out int bodyOffset)
        {
            buffer = new byte[Math.Min(MaxHeaderBytes, 16384)];
            int length = 0;
            headerLength = -1;
            bodyOffset = 0;
            byte[] chunk = new byte[4096];
            while (headerLength < 0)
            {
                int read = stream.Read(chunk, 0, chunk.Length);
                if (read <= 0)
                    break;
                if (length + read > MaxHeaderBytes)
                {
                    availableLength = 0;
                    return false;
                }
                if (length + read > buffer.Length)
                {
                    int newSize = Math.Min(MaxHeaderBytes, Math.Max(buffer.Length * 2, length + read));
                    Array.Resize(ref buffer, newSize);
                }
                Buffer.BlockCopy(chunk, 0, buffer, length, read);
                length += read;
                headerLength = FindHeaderEnd(buffer, length);
            }
            availableLength = length;
            if (headerLength < 0)
                return false;
            bodyOffset = headerLength + 4;
            return true;
        }

        private static int FindHeaderEnd(byte[] buffer, int length)
        {
            for (int i = 0; i + 3 < length; i++)
            {
                if (buffer[i] == 13 && buffer[i + 1] == 10 && buffer[i + 2] == 13 && buffer[i + 3] == 10)
                    return i;
            }
            return -1;
        }

        private static int ReadContentLength(string[] headerLines)
        {
            for (int i = 1; i < headerLines.Length; i++)
            {
                string line = headerLines[i];
                int colon = line.IndexOf(':');
                if (colon <= 0)
                    continue;
                if (!line.Substring(0, colon).Trim().Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                    continue;
                int length;
                if (int.TryParse(line.Substring(colon + 1).Trim(), out length) && length >= 0)
                    return length;
                return -1;
            }
            return 0;
        }

        private static void WriteResponse(NetworkStream stream, int code, string reason, string body)
        {
            byte[] bodyBytes = string.IsNullOrEmpty(body) ? new byte[0] : Encoding.UTF8.GetBytes(body);
            var builder = new StringBuilder();
            builder.Append("HTTP/1.1 ").Append(code).Append(' ').Append(reason).Append("\r\n");
            builder.Append("Content-Type: application/json; charset=utf-8\r\n");
            builder.Append("Content-Length: ").Append(bodyBytes.Length).Append("\r\n");
            builder.Append("Cache-Control: no-store\r\n");
            builder.Append("Connection: close\r\n");
            builder.Append("X-Content-Type-Options: nosniff\r\n\r\n");
            byte[] headerBytes = Encoding.ASCII.GetBytes(builder.ToString());
            stream.Write(headerBytes, 0, headerBytes.Length);
            if (bodyBytes.Length > 0)
                stream.Write(bodyBytes, 0, bodyBytes.Length);
            stream.Flush();
        }

        private static string Escape(string value)
        {
            if (value == null)
                return "";
            return value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");
        }
    }
}
