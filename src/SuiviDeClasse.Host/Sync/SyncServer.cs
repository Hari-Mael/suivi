using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using SuiviDeClasse.Data;

namespace SuiviDeClasse.Host.Sync
{
    public sealed class SyncServer : IDisposable
    {
        public const int DefaultPort = 8765;
        private const int MaxHeaderBytes = 16 * 1024;
        private const int MaxBodyBytes = 16 * 1024 * 1024;

        private readonly TcpListener listener;
        private readonly DeviceStore devices;
        private readonly PairingCode pairing;
        private readonly RecordStore records;
        private readonly FileStore files;
        private readonly string serverName;
        private volatile bool running;

        public SyncServer(int port, DeviceStore devices, PairingCode pairing, RecordStore records, FileStore files, string serverName)
        {
            this.files = files ?? throw new ArgumentNullException(nameof(files));
            this.records = records ?? throw new ArgumentNullException(nameof(records));
            this.devices = devices ?? throw new ArgumentNullException(nameof(devices));
            this.pairing = pairing ?? throw new ArgumentNullException(nameof(pairing));
            this.serverName = string.IsNullOrWhiteSpace(serverName) ? "Ordinateur" : serverName;
            listener = new TcpListener(IPAddress.Any, port);
        }

        public void Start()
        {
            listener.Start();
            running = true;
            var thread = new Thread(AcceptLoop) { IsBackground = true, Name = "SuiviSync" };
            thread.Start();
        }

        public void Stop()
        {
            running = false;
            try
            {
                listener.Stop();
            }
            catch (Exception)
            {
            }
        }

        public void Dispose()
        {
            Stop();
        }

        private void AcceptLoop()
        {
            while (running)
            {
                TcpClient client;
                try
                {
                    client = listener.AcceptTcpClient();
                }
                catch (Exception)
                {
                    break;
                }
                ThreadPool.QueueUserWorkItem(state => HandleClient((TcpClient)state), client);
            }
        }

        private void HandleClient(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = 30000;
                    client.SendTimeout = 30000;
                    NetworkStream stream = client.GetStream();

                    HttpRequest request;
                    if (!HttpRequest.TryRead(stream, out request))
                    {
                        WriteResponse(stream, 400, new { error = "requete_invalide" });
                        return;
                    }

                    Reply reply = Route(request);
                    WriteResponse(stream, reply.Status, reply.Body);
                }
                catch (Exception)
                {
                }
            }
        }

        private Reply Route(HttpRequest request)
        {
            if (request.Method == "GET" && request.Path == "/hello")
            {
                return Reply.Ok(new { app = "SuiviDeClasse", name = serverName, protocol = 1 });
            }

            if (request.Method == "POST" && request.Path == "/pair")
            {
                PairRequest body = null;
                try
                {
                    body = JsonConvert.DeserializeObject<PairRequest>(request.Body);
                }
                catch (JsonException)
                {
                }

                if (body == null || string.IsNullOrWhiteSpace(body.Code))
                {
                    return Reply.Of(400, new { error = "requete_invalide" });
                }

                if (!pairing.TryConsume(body.Code.Trim()))
                {
                    return Reply.Of(403, new { error = "code_invalide" });
                }

                string token = NewToken();
                string name = string.IsNullOrWhiteSpace(body.Name) ? "Appareil" : body.Name.Trim();
                string deviceId = devices.Add(name, DeviceStore.HashToken(token));
                return Reply.Ok(new { token = token, deviceId = deviceId });
            }

            if (request.Method == "GET" && request.Path == "/status")
            {
                string token = BearerToken(request);
                if (token != null && devices.Touch(DeviceStore.HashToken(token)))
                {
                    return Reply.Ok(new { ok = true, name = serverName });
                }
                return Reply.Of(401, new { error = "non_appaire" });
            }

            if (request.Method == "POST" && request.Path == "/sync")
            {
                string token = BearerToken(request);
                if (token == null || !devices.Touch(DeviceStore.HashToken(token)))
                {
                    return Reply.Of(401, new { error = "non_appaire" });
                }

                string plain = SyncCrypto.Open(token, request.Body);
                if (plain == null)
                {
                    return Reply.Of(400, new { error = "chiffrement" });
                }

                SyncRequest sync = JsonConvert.DeserializeObject<SyncRequest>(plain);
                SyncResponse result = records.Synchronize(sync.Since, sync.Push);
                return Reply.Ok(new { envelope = SyncCrypto.Seal(token, JsonConvert.SerializeObject(result)) });
            }

            string pathOnly = request.Path.Split('?')[0];
            if (pathOnly.StartsWith("/file/"))
            {
                string token = BearerToken(request);
                if (token == null || !devices.Touch(DeviceStore.HashToken(token)))
                {
                    return Reply.Of(401, new { error = "non_appaire" });
                }

                string fileId = Query(request, "id");
                if (string.IsNullOrEmpty(fileId))
                {
                    return Reply.Of(400, new { error = "identifiant" });
                }

                if (request.Method == "GET" && pathOnly == "/file/status")
                {
                    bool complete;
                    long bytes;
                    files.Status(fileId, out complete, out bytes);
                    return Reply.Ok(new { envelope = SyncCrypto.Seal(token, JsonConvert.SerializeObject(new { complete = complete, bytes = bytes })) });
                }

                if (request.Method == "GET" && pathOnly == "/file/chunk")
                {
                    int index = int.Parse(Query(request, "index"));
                    string data = files.ReadChunkBase64(fileId, index);
                    return Reply.Ok(new { envelope = SyncCrypto.Seal(token, JsonConvert.SerializeObject(new { d = data })) });
                }

                if (request.Method == "POST" && pathOnly == "/file/begin")
                {
                    long size = long.Parse(Query(request, "size"));
                    files.Resume(fileId, size);
                    return Reply.Ok(new { ok = true });
                }

                if (request.Method == "POST" && pathOnly == "/file/chunk")
                {
                    int index = int.Parse(Query(request, "index"));
                    string plain = SyncCrypto.Open(token, request.Body);
                    if (plain == null)
                    {
                        return Reply.Of(400, new { error = "chiffrement" });
                    }
                    ChunkBody body = JsonConvert.DeserializeObject<ChunkBody>(plain);
                    files.Chunk(fileId, index, body.D);
                    return Reply.Ok(new { ok = true });
                }

                if (request.Method == "POST" && pathOnly == "/file/end")
                {
                    long size = long.Parse(Query(request, "size"));
                    files.End(fileId, size);
                    return Reply.Ok(new { ok = true });
                }

                return Reply.Of(404, new { error = "introuvable" });
            }

            return Reply.Of(404, new { error = "introuvable" });
        }

        private static string Query(HttpRequest request, string key)
        {
            int q = request.Path.IndexOf('?');
            if (q < 0)
            {
                return null;
            }
            foreach (string pair in request.Path.Substring(q + 1).Split('&'))
            {
                int eq = pair.IndexOf('=');
                if (eq > 0 && pair.Substring(0, eq) == key)
                {
                    return Uri.UnescapeDataString(pair.Substring(eq + 1));
                }
            }
            return null;
        }

        private sealed class ChunkBody
        {
            [JsonProperty("d")] public string D { get; set; }
        }

        private static string BearerToken(HttpRequest request)
        {
            string value;
            if (!request.Headers.TryGetValue("Authorization", out value))
            {
                return null;
            }
            const string prefix = "Bearer ";
            if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return value.Substring(prefix.Length).Trim();
            }
            return null;
        }

        private static string NewToken()
        {
            using (var rng = new RNGCryptoServiceProvider())
            {
                byte[] bytes = new byte[32];
                rng.GetBytes(bytes);
                return Convert.ToBase64String(bytes);
            }
        }

        private static void WriteResponse(Stream stream, int status, object body)
        {
            byte[] payload = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(body));
            string reason;
            switch (status)
            {
                case 200: reason = "OK"; break;
                case 400: reason = "Bad Request"; break;
                case 401: reason = "Unauthorized"; break;
                case 403: reason = "Forbidden"; break;
                case 404: reason = "Not Found"; break;
                default: reason = "Error"; break;
            }

            string head =
                "HTTP/1.1 " + status + " " + reason + "\r\n" +
                "Content-Type: application/json; charset=utf-8\r\n" +
                "Content-Length: " + payload.Length + "\r\n" +
                "Connection: close\r\n\r\n";
            byte[] headBytes = Encoding.ASCII.GetBytes(head);
            stream.Write(headBytes, 0, headBytes.Length);
            stream.Write(payload, 0, payload.Length);
            stream.Flush();
        }

        private sealed class PairRequest
        {
            public string Code { get; set; }
            public string Name { get; set; }
        }

        private sealed class Reply
        {
            public int Status { get; private set; }
            public object Body { get; private set; }

            public static Reply Ok(object body)
            {
                return new Reply { Status = 200, Body = body };
            }

            public static Reply Of(int status, object body)
            {
                return new Reply { Status = status, Body = body };
            }
        }

        private sealed class HttpRequest
        {
            public string Method { get; private set; }
            public string Path { get; private set; }
            public Dictionary<string, string> Headers { get; private set; }
            public string Body { get; private set; }

            public static bool TryRead(Stream stream, out HttpRequest request)
            {
                request = null;
                var buffer = new List<byte>();
                var one = new byte[1];
                int headerEnd = -1;

                while (headerEnd < 0)
                {
                    int n = stream.Read(one, 0, 1);
                    if (n == 0)
                    {
                        return false;
                    }
                    buffer.Add(one[0]);
                    if (buffer.Count > MaxHeaderBytes)
                    {
                        return false;
                    }
                    int c = buffer.Count;
                    if (c >= 4 && buffer[c - 4] == 13 && buffer[c - 3] == 10 && buffer[c - 2] == 13 && buffer[c - 1] == 10)
                    {
                        headerEnd = c;
                    }
                }

                string head = Encoding.ASCII.GetString(buffer.ToArray(), 0, headerEnd);
                string[] lines = head.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
                if (lines.Length == 0)
                {
                    return false;
                }

                string[] parts = lines[0].Split(' ');
                if (parts.Length < 2)
                {
                    return false;
                }

                var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 1; i < lines.Length; i++)
                {
                    int colon = lines[i].IndexOf(':');
                    if (colon > 0)
                    {
                        headers[lines[i].Substring(0, colon).Trim()] = lines[i].Substring(colon + 1).Trim();
                    }
                }

                int length = 0;
                string lengthText;
                if (headers.TryGetValue("Content-Length", out lengthText))
                {
                    if (!int.TryParse(lengthText, out length) || length < 0 || length > MaxBodyBytes)
                    {
                        return false;
                    }
                }

                byte[] body = new byte[length];
                int read = 0;
                while (read < length)
                {
                    int n = stream.Read(body, read, length - read);
                    if (n == 0)
                    {
                        return false;
                    }
                    read += n;
                }

                request = new HttpRequest
                {
                    Method = parts[0],
                    Path = parts[1],
                    Headers = headers,
                    Body = Encoding.UTF8.GetString(body)
                };
                return true;
            }
        }
    }
}
