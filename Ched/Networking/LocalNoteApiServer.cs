using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Newtonsoft.Json;

namespace Ched.Networking
{
    public sealed class LocalNoteApiServer : IDisposable
    {
        public const int DefaultPort = 12323;

        private const int MaximumHeaderBytes = 32 * 1024;
        private const int MaximumBodyBytes = 2 * 1024 * 1024;

        private readonly Func<SelectionApiModel> getSelection;
        private readonly Action<SelectionApiModel> replaceSelection;
        private readonly object syncRoot = new object();
        private readonly HashSet<TcpClient> clients = new HashSet<TcpClient>();

        private TcpListener listener;
        private CancellationTokenSource cancellation;
        private string token;

        public LocalNoteApiServer(Func<SelectionApiModel> getSelection, Action<SelectionApiModel> replaceSelection)
        {
            this.getSelection = getSelection ?? throw new ArgumentNullException(nameof(getSelection));
            this.replaceSelection = replaceSelection ?? throw new ArgumentNullException(nameof(replaceSelection));
        }

        public bool IsRunning
        {
            get
            {
                lock (syncRoot) return listener != null;
            }
        }

        public string Address => "http://127.0.0.1:" + DefaultPort + "/";

        public string Token
        {
            get
            {
                lock (syncRoot) return token;
            }
        }

        public void Start()
        {
            lock (syncRoot)
            {
                if (listener != null) return;

                var newListener = new TcpListener(IPAddress.Loopback, DefaultPort);
                newListener.Start();
                listener = newListener;
                cancellation = new CancellationTokenSource();
                token = CreateToken();
                Task.Run(() => AcceptLoop(newListener, cancellation.Token));
            }
        }

        public void Stop()
        {
            TcpListener listenerToStop;
            CancellationTokenSource cancellationToDispose;
            TcpClient[] clientsToClose;
            lock (syncRoot)
            {
                listenerToStop = listener;
                cancellationToDispose = cancellation;
                clientsToClose = clients.ToArray();
                listener = null;
                cancellation = null;
                token = null;
                clients.Clear();
            }

            cancellationToDispose?.Cancel();
            try { listenerToStop?.Stop(); } catch (SocketException) { }
            foreach (var client in clientsToClose)
            {
                try { client.Close(); } catch (SocketException) { }
            }
            cancellationToDispose?.Dispose();
        }

        public void Dispose()
        {
            Stop();
        }

        private async Task AcceptLoop(TcpListener activeListener, CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await activeListener.AcceptTcpClientAsync().ConfigureAwait(false);
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (SocketException)
                {
                    if (cancellationToken.IsCancellationRequested) break;
                    continue;
                }

                lock (syncRoot)
                {
                    if (listener != activeListener)
                    {
                        client.Close();
                        break;
                    }
                    clients.Add(client);
                }
                _ = Task.Run(() => HandleClient(client, cancellationToken));
            }
        }

        private async Task HandleClient(TcpClient client, CancellationToken cancellationToken)
        {
            try
            {
                client.ReceiveTimeout = 10000;
                client.SendTimeout = 10000;
                using (client)
                using (var stream = client.GetStream())
                {
                    try
                    {
                        var request = await ReadRequest(stream, cancellationToken).ConfigureAwait(false);
                        await Dispatch(stream, request, cancellationToken).ConfigureAwait(false);
                    }
                    catch (RequestException ex)
                    {
                        await TryWriteJsonError(stream, ex.StatusCode, ex.Message).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        await TryWriteJsonError(stream, 500, ex.Message).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception) { }
            finally
            {
                lock (syncRoot) clients.Remove(client);
            }
        }

        private static async Task TryWriteJsonError(NetworkStream stream, int statusCode, string message)
        {
            try
            {
                await WriteJsonError(stream, statusCode, message, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception) { }
        }

        private async Task Dispatch(NetworkStream stream, HttpRequest request, CancellationToken cancellationToken)
        {
            string path = request.Path.Split('?')[0];
            if (request.Method == "GET" && path == "/")
            {
                await WriteResponse(stream, 200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(CreatePage()), cancellationToken).ConfigureAwait(false);
                return;
            }
            if (request.Method == "GET" && path == "/api/selection")
            {
                string json = SelectionApiSerializer.Serialize(getSelection());
                await WriteResponse(stream, 200, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json), cancellationToken).ConfigureAwait(false);
                return;
            }
            if (request.Method == "PUT" && path == "/api/selection")
            {
                string expectedToken;
                lock (syncRoot) expectedToken = token;
                // 兼容旧的 X-Ched-Token
                if (!(request.Headers.TryGetValue("X-onEDitor-Token", out string requestToken)
                        || request.Headers.TryGetValue("X-Ched-Token", out requestToken))
                    || string.IsNullOrEmpty(expectedToken)
                    || !FixedTimeEquals(expectedToken, requestToken))
                    throw new RequestException(403, "写入令牌无效。");
                if (request.Body.Length == 0) throw new RequestException(400, "请求正文不能为空。");

                SelectionApiModel model;
                try
                {
                    model = SelectionApiSerializer.Deserialize(Encoding.UTF8.GetString(request.Body));
                    SelectionApiSerializer.Validate(model);
                }
                catch (JsonException ex)
                {
                    throw new RequestException(400, "JSON 无效：" + ex.Message);
                }
                catch (ArgumentException ex)
                {
                    throw new RequestException(400, ex.Message);
                }

                try
                {
                    replaceSelection(model);
                }
                catch (StaleSelectionException ex)
                {
                    throw new RequestException(409, ex.Message);
                }

                string json = SelectionApiSerializer.Serialize(getSelection());
                await WriteResponse(stream, 200, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json), cancellationToken).ConfigureAwait(false);
                return;
            }

            if (path == "/" || path == "/api/selection")
                throw new RequestException(405, "不支持此 HTTP 方法。");
            throw new RequestException(404, "接口不存在。");
        }

        private static async Task<HttpRequest> ReadRequest(NetworkStream stream, CancellationToken cancellationToken)
        {
            var headerBuffer = new MemoryStream();
            int matched = 0;
            byte[] endMarker = { 13, 10, 13, 10 };
            while (matched < endMarker.Length)
            {
                int value = await ReadByte(stream, cancellationToken).ConfigureAwait(false);
                if (value < 0) throw new RequestException(400, "HTTP 请求不完整。");
                headerBuffer.WriteByte((byte)value);
                if (headerBuffer.Length > MaximumHeaderBytes) throw new RequestException(413, "HTTP 请求头过大。");
                matched = value == endMarker[matched] ? matched + 1 : (value == endMarker[0] ? 1 : 0);
            }

            string headerText = Encoding.ASCII.GetString(headerBuffer.ToArray());
            string[] lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.None);
            string[] requestLine = lines[0].Split(' ');
            if (requestLine.Length != 3 || !requestLine[2].StartsWith("HTTP/1.", StringComparison.Ordinal))
                throw new RequestException(400, "HTTP 请求行无效。");

            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in lines.Skip(1).Where(p => p.Length > 0))
            {
                int separator = line.IndexOf(':');
                if (separator <= 0) throw new RequestException(400, "HTTP 请求头无效。");
                string name = line.Substring(0, separator).Trim();
                string value = line.Substring(separator + 1).Trim();
                if (headers.ContainsKey(name)) throw new RequestException(400, "不支持重复的 HTTP 请求头。");
                headers.Add(name, value);
            }

            if (headers.ContainsKey("Transfer-Encoding"))
                throw new RequestException(400, "不支持 Transfer-Encoding。");

            int contentLength = 0;
            if (headers.TryGetValue("Content-Length", out string contentLengthText)
                && (!int.TryParse(contentLengthText, out contentLength) || contentLength < 0))
                throw new RequestException(400, "Content-Length 无效。");
            if (contentLength > MaximumBodyBytes) throw new RequestException(413, "请求正文过大。");

            var body = new byte[contentLength];
            int offset = 0;
            while (offset < body.Length)
            {
                int read = await stream.ReadAsync(body, offset, body.Length - offset, cancellationToken).ConfigureAwait(false);
                if (read == 0) throw new RequestException(400, "HTTP 请求正文不完整。");
                offset += read;
            }

            return new HttpRequest(requestLine[0].ToUpperInvariant(), requestLine[1], headers, body);
        }

        private static async Task<int> ReadByte(Stream stream, CancellationToken cancellationToken)
        {
            var buffer = new byte[1];
            int read = await stream.ReadAsync(buffer, 0, 1, cancellationToken).ConfigureAwait(false);
            return read == 0 ? -1 : buffer[0];
        }

        private static Task WriteJsonError(NetworkStream stream, int statusCode, string message, CancellationToken cancellationToken)
        {
            string json = JsonConvert.SerializeObject(new { error = message }, Formatting.Indented);
            return WriteResponse(stream, statusCode, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json), cancellationToken);
        }

        private static async Task WriteResponse(NetworkStream stream, int statusCode, string contentType, byte[] body, CancellationToken cancellationToken)
        {
            string header = "HTTP/1.1 " + statusCode + " " + GetReasonPhrase(statusCode) + "\r\n"
                + "Content-Type: " + contentType + "\r\n"
                + "Content-Length: " + body.Length + "\r\n"
                + "Cache-Control: no-store\r\n"
                + "X-Content-Type-Options: nosniff\r\n"
                + "Connection: close\r\n\r\n";
            byte[] headerBytes = Encoding.ASCII.GetBytes(header);
            await stream.WriteAsync(headerBytes, 0, headerBytes.Length, cancellationToken).ConfigureAwait(false);
            await stream.WriteAsync(body, 0, body.Length, cancellationToken).ConfigureAwait(false);
        }

        private string CreatePage()
        {
            string pageToken;
            lock (syncRoot) pageToken = token;
            string title = WebUtility.HtmlEncode(Program.ApplicationName) + " 网络接口";
            return @"<!doctype html>
<html lang=""zh-CN""><head><meta charset=""utf-8""><meta name=""viewport"" content=""width=device-width,initial-scale=1""><title>" + title + @"</title>
<style>body{font:14px sans-serif;margin:20px;max-width:1100px}textarea{box-sizing:border-box;width:100%;height:55vh;font:13px Consolas,monospace}button{margin:0 8px 8px 0;padding:6px 14px}#status{white-space:pre-wrap;margin:8px 0}details{margin:12px 0}li{margin:3px 0}code{background:#eee;padding:0 3px}</style></head>
<body><h1>" + title + @"</h1><p>读取 / 替换编辑器中当前选区内的音符，可用于自定义脚本、批处理、交给 LLM 处理谱面或调试。应用更改后可以在编辑器里撤销。</p>
<button id=""refresh"">刷新</button><button id=""apply"">应用 JSON</button><div id=""status""></div><textarea id=""json"" spellcheck=""false""></textarea>
<details open><summary>参考</summary>
<ul>
<li>接口：<code>GET /api/selection</code> 读取选区，<code>PUT /api/selection</code> 用提交的 notes 替换选区内的全部音符（<code>ApiVersion</code> 为 1 或 2）。</li>
<li>写入需要令牌：请求头 <code>X-onEDitor-Token: <span id=""token""></span></code>（旧的 <code>X-Ched-Token</code> 同样有效）。</li>
<li>返回 409 表示选区已变化，需要先刷新（<code>Revision</code> 必须与读取时一致）。</li>
<li><code>notes</code> 各集合：<code>taps</code>；<code>exTaps</code>（BELL）；<code>flicks</code>；<code>damages</code>；<code>bullets</code>（绑定 damage）；
<code>holds</code>（variant 0 普通 / 3 / 4 / 5 / 6 为 N-key 段落）；<code>slides</code>（variant 0 普通 / 1 场地 / 2 激光，<code>missingColor</code>，<code>beamShootOffset</code>）；
<code>lines</code>（kind 0-5：左边界 / 右边界 / 红 / 绿 / 蓝 / 自定义）；<code>lineChips</code> / <code>lineLongs</code>（绑定在 slide / hold / line 宿主上，<code>isEx</code> 为 EX 化）；<code>slas</code>；<code>crushes</code>。</li>
<li>laneIndex 是 lane 坐标（游戏区为 0 至 24，两侧留白可到 -6 至 30），tick 以 <code>TicksPerBeat</code>（每拍的 tick 数）为单位。绑定音符的 tick 相对宿主起点保存。</li>
</ul></details>
<script>const token='" + pageToken + @"';document.querySelector('#token').textContent=token;const area=document.querySelector('#json'),status=document.querySelector('#status');
async function refresh(){status.textContent='读取中…';try{const r=await fetch('/api/selection',{cache:'no-store'}),t=await r.text();if(!r.ok)throw new Error(t);area.value=t;status.textContent='已读取当前选区。';}catch(e){status.textContent='错误：'+e.message;}}
async function apply(){status.textContent='应用中…';try{const r=await fetch('/api/selection',{method:'PUT',headers:{'Content-Type':'application/json','X-onEDitor-Token':token},body:area.value}),t=await r.text();if(!r.ok)throw new Error(t);area.value=t;status.textContent='修改成功。';}catch(e){status.textContent='错误：'+e.message;}}
document.querySelector('#refresh').onclick=refresh;document.querySelector('#apply').onclick=apply;refresh();</script></body></html>";
        }

        private static string CreateToken()
        {
            var bytes = new byte[32];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        }

        private static bool FixedTimeEquals(string expected, string actual)
        {
            byte[] expectedBytes = Encoding.UTF8.GetBytes(expected ?? string.Empty);
            byte[] actualBytes = Encoding.UTF8.GetBytes(actual ?? string.Empty);
            int difference = expectedBytes.Length ^ actualBytes.Length;
            int length = Math.Max(expectedBytes.Length, actualBytes.Length);
            for (int i = 0; i < length; i++)
            {
                byte left = i < expectedBytes.Length ? expectedBytes[i] : (byte)0;
                byte right = i < actualBytes.Length ? actualBytes[i] : (byte)0;
                difference |= left ^ right;
            }
            return difference == 0;
        }

        private static string GetReasonPhrase(int statusCode)
        {
            switch (statusCode)
            {
                case 200: return "OK";
                case 400: return "Bad Request";
                case 403: return "Forbidden";
                case 404: return "Not Found";
                case 405: return "Method Not Allowed";
                case 409: return "Conflict";
                case 413: return "Payload Too Large";
                default: return "Internal Server Error";
            }
        }

        private sealed class HttpRequest
        {
            public string Method { get; }
            public string Path { get; }
            public Dictionary<string, string> Headers { get; }
            public byte[] Body { get; }

            public HttpRequest(string method, string path, Dictionary<string, string> headers, byte[] body)
            {
                Method = method;
                Path = path;
                Headers = headers;
                Body = body;
            }
        }

        private sealed class RequestException : Exception
        {
            public int StatusCode { get; }

            public RequestException(int statusCode, string message) : base(message)
            {
                StatusCode = statusCode;
            }
        }
    }
}
