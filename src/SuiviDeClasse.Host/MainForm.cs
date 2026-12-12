using System;
using System.IO;
using Newtonsoft.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using SuiviDeClasse.Core.Rules;
using SuiviDeClasse.Data;

namespace SuiviDeClasse.Host
{
    public sealed class MainForm : Form
    {
        private const string AppHost = "suivi.local";

        private readonly WebView2 webView = new WebView2 { Dock = DockStyle.Fill };
        private readonly SqliteStudentStore store;
        private readonly KeyValueStore keyValues;
        private readonly RecordStore recordStore;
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
            bridge = new BridgeHost(store, new StudentRules(), keyValues, recordStore);

            Controls.Add(webView);
            Load += async (sender, args) => await InitializeSafelyAsync();
            FormClosed += (sender, args) =>
            {
                store.Dispose();
                keyValues.Dispose();
                recordStore.Dispose();
            };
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
                if (!args.Uri.StartsWith("https://" + AppHost + "/", StringComparison.OrdinalIgnoreCase))
                {
                    args.Cancel = true;
                }
            };
            core.NewWindowRequested += (sender, args) => args.Handled = true;
            core.WebMessageReceived += OnWebMessageReceived;

            core.Navigate("https://" + AppHost + "/index.html");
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
