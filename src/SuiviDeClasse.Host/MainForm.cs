using System;
using System.IO;
using Newtonsoft.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using SuiviDeClasse.Core.Rules;
using SuiviDeClasse.Data;
using SuiviDeClasse.Host.Sync;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace SuiviDeClasse.Host
{
    public sealed class MainForm : Form
    {
        private const string AppHost = "suivi.local";

        private readonly WebView2 webView = new WebView2 { Dock = DockStyle.Fill };
        private readonly SqliteStudentStore store;
        private readonly KeyValueStore keyValues;
        private readonly RecordStore recordStore;
        private readonly DeviceStore devices;
        private readonly PairingCode pairing = new PairingCode();
        private readonly MenuStrip menu = new MenuStrip();
        private SyncServer syncServer;
        private DiscoveryListener discovery;
        private readonly FileStore fileStore;
        private CoreWebView2Environment webEnvironment;
        private const string PreviewHost = "fichiers.suivi.local";
        private readonly BridgeHost bridge;

        public MainForm()
        {
            Text = "Suivi de classe";
            Width = 1280;
            Height = 800;

            string dataDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SuiviDeClasse");
            Directory.CreateDirectory(dataDirectory);

            string databasePath = Path.Combine(dataDirectory, "suivi.db");
            store = new SqliteStudentStore(databasePath);
            keyValues = new KeyValueStore(databasePath);
            recordStore = new RecordStore(databasePath);
            devices = new DeviceStore(databasePath);
            fileStore = new FileStore(Path.Combine(dataDirectory, "cours"), long.MaxValue);
            bridge = new BridgeHost(store, new StudentRules(), keyValues, recordStore, fileStore);

            Controls.Add(webView);
            BuildMenu();
            Controls.Add(menu);
            MainMenuStrip = menu;
            Load += async (sender, args) =>
            {
                StartSync();
                await InitializeSafelyAsync();
            };
            FormClosed += (sender, args) =>
            {
                store.Dispose();
                keyValues.Dispose();
                recordStore.Dispose();
                if (syncServer != null) syncServer.Stop();
                if (discovery != null) discovery.Stop();
                devices.Dispose();
            };
        }

        private void BuildMenu()
        {
            var syncMenu = new ToolStripMenuItem("Synchronisation");
            syncMenu.DropDownItems.Add(new ToolStripMenuItem("Code d'appairage…", null, (sender, args) => ShowPairingCode()));
            syncMenu.DropDownItems.Add(new ToolStripMenuItem("Appareils appairés…", null, (sender, args) => ShowDevices()));
            menu.Items.Add(syncMenu);
        }

        private void StartSync()
        {
            try
            {
                syncServer = new SyncServer(SyncServer.DefaultPort, devices, pairing, recordStore, fileStore, Environment.MachineName);
                syncServer.Start();
                discovery = new DiscoveryListener(Environment.MachineName, SyncServer.DefaultPort);
                discovery.Start();
            }
            catch (Exception error)
            {
                MessageBox.Show(
                    "Synchronisation indisponible : " + error.Message + "\n\n" +
                    "Le port " + SyncServer.DefaultPort + " est peut-être déjà utilisé. " +
                    "Le reste de l'application fonctionne normalement.",
                    "Suivi de classe", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static string LocalAddresses()
        {
            var addresses = new List<string>();
            foreach (NetworkInterface network in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (network.OperationalStatus != OperationalStatus.Up || network.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                {
                    continue;
                }
                foreach (UnicastIPAddressInformation address in network.GetIPProperties().UnicastAddresses)
                {
                    if (address.Address.AddressFamily == AddressFamily.InterNetwork)
                    {
                        addresses.Add(address.Address.ToString());
                    }
                }
            }
            return addresses.Count == 0 ? "adresse introuvable" : string.Join(" ou ", addresses);
        }

        private void ShowPairingCode()
        {
            string port = SyncServer.DefaultPort.ToString();
            MessageBox.Show(
                "Code d'appairage : " + pairing.Current + "\n\n" +
                "Valable jusqu'à " + pairing.ExpiresAt.ToLocalTime().ToString("HH:mm") + ".\n" +
                "Adresse de cet ordinateur : " + LocalAddresses() + " (port " + port + ").\n\n" +
                "Le téléphone doit être sur le même wifi.",
                "Code d'appairage", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ShowDevices()
        {
            List<DeviceInfo> list = devices.List();
            string text = list.Count == 0
                ? "Aucun appareil appairé."
                : string.Join("\n", list.Select(d => d.Name + " (dernière connexion : " +
                    DateTimeOffset.FromUnixTimeMilliseconds(d.LastSeen).ToLocalTime().ToString("dd/MM/yyyy HH:mm") + ")"));
            MessageBox.Show(text, "Appareils appairés", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private async Task InitializeSafelyAsync()
        {
            try
            {
                await InitializeWebViewAsync();
            }
            catch (Exception error)
            {
                MessageBox.Show(
                    "Impossible d'afficher l'interface.\n\n" + error.Message + "\n\n" +
                    "Vérifie que le dossier WebView2Runtime (runtime 109 correspondant à ton Windows " +
                    "32 ou 64 bits) est bien placé à côté de SuiviDeClasse.exe.",
                    "Suivi de classe", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
            }
        }

        private async Task InitializeWebViewAsync()
        {
            CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(
                FixedRuntimeDirectory(), WebView2DataDirectory());
            webEnvironment = environment;
            await webView.EnsureCoreWebView2Async(environment);

            CoreWebView2 core = webView.CoreWebView2;
            await core.AddScriptToExecuteOnDocumentCreatedAsync(
                "window.__suiviPreload = " + JsonConvert.SerializeObject(keyValues.GetAll()) + "; window.__suiviRecords = " + JsonConvert.SerializeObject(recordStore.GetActive()) + ";");
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.SetVirtualHostNameToFolderMapping(
                AppHost,
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Web"),
                CoreWebView2HostResourceAccessKind.Allow);

            core.NavigationStarting += (sender, args) =>
            {
                if (!args.Uri.StartsWith("https://" + AppHost + "/", StringComparison.OrdinalIgnoreCase) &&
                    !args.Uri.StartsWith("https://" + PreviewHost + "/", StringComparison.OrdinalIgnoreCase))
                {
                    args.Cancel = true;
                }
            };
            core.NewWindowRequested += (sender, args) => args.Handled = true;
            core.WebMessageReceived += OnWebMessageReceived;
            core.AddWebResourceRequestedFilter("https://" + PreviewHost + "/*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += OnPreviewRequested;

            core.Navigate("https://" + AppHost + "/index.html");
        }

        private void OnPreviewRequested(object sender, CoreWebView2WebResourceRequestedEventArgs args)
        {
            try
            {
                var uri = new Uri(args.Request.Uri);
                string id = Uri.UnescapeDataString(uri.AbsolutePath.Trim('/'));
                string mime = "application/octet-stream";
                foreach (string pair in uri.Query.TrimStart('?').Split('&'))
                {
                    if (pair.StartsWith("m=", StringComparison.Ordinal))
                    {
                        string candidate = Uri.UnescapeDataString(pair.Substring(2));
                        if (System.Text.RegularExpressions.Regex.IsMatch(candidate, "^[a-z0-9.+-]+/[a-z0-9.+-]+$"))
                        {
                            mime = candidate;
                        }
                    }
                }

                string path = fileStore.FinalFilePath(id);
                FileStream stream = File.OpenRead(path);
                string headers = "Content-Type: " + mime + "\r\nContent-Length: " + stream.Length + "\r\n";
                args.Response = webEnvironment.CreateWebResourceResponse(stream, 200, "OK", headers);
            }
            catch (Exception)
            {
                args.Response = webEnvironment.CreateWebResourceResponse(null, 404, "Not Found", "");
            }
        }

        private void OnWebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs args)
        {
            string request = args.TryGetWebMessageAsString();
            webView.CoreWebView2.PostWebMessageAsJson(bridge.Handle(request));
        }

        private static string FixedRuntimeDirectory()
        {
            string directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "WebView2Runtime");
            return Directory.Exists(directory) ? directory : null;
        }

        private static string WebView2DataDirectory()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SuiviDeClasse", "WebView2");
        }
    }
}
