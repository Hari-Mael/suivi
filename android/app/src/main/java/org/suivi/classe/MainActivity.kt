package org.suivi.classe

import android.annotation.SuppressLint
import android.content.ContentValues
import android.content.Context
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.Environment
import android.print.PrintAttributes
import android.print.PrintManager
import android.provider.MediaStore
import android.util.Base64
import android.webkit.JavascriptInterface
import android.webkit.ValueCallback
import android.webkit.WebChromeClient
import android.webkit.WebResourceRequest
import android.webkit.WebResourceResponse
import android.webkit.WebView
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.result.contract.ActivityResultContracts
import androidx.webkit.WebViewAssetLoader
import androidx.webkit.WebViewClientCompat
import java.io.File

private const val SHIM_JS = """
(function () {
    document.addEventListener('click', function (e) {
        var link = e.target && e.target.closest ? e.target.closest('a[download]') : null;
        if (!link || link.href.indexOf('blob:') !== 0) return;
        e.preventDefault();
        e.stopImmediatePropagation();
        var name = link.getAttribute('download') || 'fichier';
        fetch(link.href).then(function (r) { return r.blob(); }).then(function (blob) {
            var reader = new FileReader();
            reader.onload = function () {
                AndroidBridge.saveFile(name, String(reader.result).split(',')[1], blob.type || 'application/octet-stream');
            };
            reader.readAsDataURL(blob);
        });
    }, true);
    window.print = function () { AndroidBridge.printPage(); };
})();
"""

class MainActivity : ComponentActivity() {

    private lateinit var webView: WebView
    private var filePathCallback: ValueCallback<Array<Uri>>? = null

    private val fileChooser = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { result ->
        filePathCallback?.onReceiveValue(WebChromeClient.FileChooserParams.parseResult(result.resultCode, result.data))
        filePathCallback = null
    }

    private val assetLoader = WebViewAssetLoader.Builder()
        .addPathHandler("/assets/", WebViewAssetLoader.AssetsPathHandler(this))
        .build()

    @SuppressLint("SetJavaScriptEnabled")
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)

        webView = WebView(this)
        setContentView(webView)

        webView.settings.javaScriptEnabled = true
        webView.settings.domStorageEnabled = true
        webView.settings.allowFileAccess = false
        webView.settings.allowContentAccess = false

        webView.addJavascriptInterface(AndroidBridge(), "AndroidBridge")

        webView.webViewClient = object : WebViewClientCompat() {
            override fun shouldInterceptRequest(view: WebView, request: WebResourceRequest): WebResourceResponse? =
                assetLoader.shouldInterceptRequest(request.url)

            override fun onPageFinished(view: WebView, url: String?) {
                view.evaluateJavascript(SHIM_JS, null)
            }
        }

        webView.webChromeClient = object : WebChromeClient() {
            override fun onShowFileChooser(
                view: WebView,
                callback: ValueCallback<Array<Uri>>,
                params: FileChooserParams
            ): Boolean {
                filePathCallback?.onReceiveValue(null)
                filePathCallback = callback
                fileChooser.launch(params.createIntent())
                return true
            }
        }

        webView.loadUrl("https://appassets.androidplatform.net/assets/index.html")
    }

    private fun saveWithMediaStore(name: String, mime: String, bytes: ByteArray): String {
        val values = ContentValues().apply {
            put(MediaStore.Downloads.DISPLAY_NAME, name)
            put(MediaStore.Downloads.MIME_TYPE, mime)
            put(MediaStore.Downloads.IS_PENDING, 1)
        }
        val uri = contentResolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, values)
            ?: throw IllegalStateException("Impossible de créer le fichier")
        contentResolver.openOutputStream(uri)?.use { it.write(bytes) }
        values.clear()
        values.put(MediaStore.Downloads.IS_PENDING, 0)
        contentResolver.update(uri, values, null, null)
        return "Téléchargements/$name"
    }

    private fun saveToAppFolder(name: String, bytes: ByteArray): String {
        val folder = getExternalFilesDir(Environment.DIRECTORY_DOWNLOADS) ?: filesDir
        val file = File(folder, name)
        file.writeBytes(bytes)
        return file.absolutePath
    }

    inner class AndroidBridge {

        @JavascriptInterface
        fun saveFile(name: String, base64: String, mime: String) {
            val bytes = Base64.decode(base64, Base64.DEFAULT)
            val location = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                saveWithMediaStore(name, mime, bytes)
            } else {
                saveToAppFolder(name, bytes)
            }
            webView.post {
                Toast.makeText(this@MainActivity, "Fichier enregistré : $location", Toast.LENGTH_LONG).show()
            }
        }

        @JavascriptInterface
        fun printPage() {
            webView.post {
                val manager = this@MainActivity.getSystemService(Context.PRINT_SERVICE) as PrintManager
                val adapter = webView.createPrintDocumentAdapter("Suivi de classe")
                manager.print("Suivi de classe", adapter, PrintAttributes.Builder().build())
            }
        }
    }
}
