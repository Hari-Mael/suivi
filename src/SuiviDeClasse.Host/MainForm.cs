using System;
using System.IO;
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
        private readonly BridgeHost bridge;

        public MainForm()
        {
            Text = "Suivi de classe";
            Width = 1280;
            Height = 800;

            string dataDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SuiviDeClasse");
            Directory.CreateDirectory(dataDirectory);

            store = new SqliteStudentStore(Path.Combine(dataDirectory, "suivi.db"));
            bridge = new BridgeHost(store, new StudentRules());

            Controls.Add(webView);
            Load += async (sender, args) => await InitializeSafelyAsync();
            FormClosed += (sender, args) => store.Dispose();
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
                    "Impossible d'afficher l'interface.\n\n" + error.Message + "\n\n" + HelpMessage(),
                    "Suivi de classe", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
            }
        }

        private async Task InitializeWebViewAsync()
        {
            CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(
                RuntimeDirectory(), WebView2DataDirectory());
            await webView.EnsureCoreWebView2Async(environment);

            CoreWebView2 core = webView.CoreWebView2;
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

        private static bool IsWindows7()
        {
            Version version = Environment.OSVersion.Version;
            return version.Major == 6 && version.Minor == 1;
        }

        private static string RuntimeDirectory()
        {
            if (!IsWindows7())
            {
                return null;
            }

            string directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "WebView2Runtime");
            if (!Directory.Exists(directory))
            {
                throw new DirectoryNotFoundException("Dossier WebView2Runtime absent sur Windows 7.");
            }
            return directory;
        }

        private static string HelpMessage()
        {
            if (IsWindows7())
            {
                return "Sur Windows 7, vérifie que le dossier WebView2Runtime (runtime 109 " +
                       "correspondant à ton Windows 32 ou 64 bits) est bien placé à côté de SuiviDeClasse.exe.";
            }
            return "Sur Windows 10 ou 11, l'interface utilise le moteur WebView2 installé avec Edge. " +
                   "S'il manque, installe « WebView2 Runtime Evergreen » depuis le site Microsoft WebView2.";
        }

        private static string WebView2DataDirectory()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SuiviDeClasse", "WebView2");
        }
    }
}
