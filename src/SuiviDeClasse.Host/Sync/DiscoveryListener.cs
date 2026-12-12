using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Newtonsoft.Json;

namespace SuiviDeClasse.Host.Sync
{
    public sealed class DiscoveryListener : IDisposable
    {
        public const int Port = 8766;
        public const string Probe = "SUIVI_DISCOVER";

        private readonly string serverName;
        private readonly int syncPort;
        private UdpClient udp;
        private volatile bool running;

        public DiscoveryListener(string serverName, int syncPort)
        {
            this.serverName = string.IsNullOrWhiteSpace(serverName) ? "Ordinateur" : serverName;
            this.syncPort = syncPort;
        }

        public void Start()
        {
            udp = new UdpClient(Port);
            running = true;
            var thread = new Thread(Loop) { IsBackground = true, Name = "SuiviDiscovery" };
            thread.Start();
        }

        public void Stop()
        {
            running = false;
            try
            {
                if (udp != null)
                {
                    udp.Close();
                }
            }
            catch (Exception)
            {
            }
        }

        public void Dispose()
        {
            Stop();
        }

        private void Loop()
        {
            var sender = new IPEndPoint(IPAddress.Any, 0);
            while (running)
            {
                try
                {
                    byte[] data = udp.Receive(ref sender);
                    if (Encoding.UTF8.GetString(data).Trim() == Probe)
                    {
                        byte[] reply = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(
                            new { app = "SuiviDeClasse", name = serverName, port = syncPort }));
                        udp.Send(reply, reply.Length, sender);
                    }
                }
                catch (Exception)
                {
                    if (!running)
                    {
                        break;
                    }
                }
            }
        }
    }
}
