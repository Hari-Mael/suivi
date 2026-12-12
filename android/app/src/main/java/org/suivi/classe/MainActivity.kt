package org.suivi.classe

import android.annotation.SuppressLint
import android.content.ContentValues
import android.content.Intent
import android.content.Context
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.Environment
import android.os.Handler
import android.os.Looper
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
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.util.concurrent.ConcurrentHashMap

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

    companion object {
        private val GALLERY_PACKAGES = listOf(
            "com.google.android.apps.photos",
            "com.miui.gallery",
            "com.sec.android.gallery3d",
            "com.coloros.gallery3d",
            "com.android.gallery3d"
        )
    }


    private lateinit var webView: WebView
    private lateinit var recordDb: RecordDb
    private lateinit var syncClient: SyncClient
    private lateinit var fileStore: FileStore
    private lateinit var fileSync: FileSync
    private var filePathCallback: ValueCallback<Array<Uri>>? = null
    private val pendingConflicts = ConcurrentHashMap<String, SyncClient.Conflict>()
    private val handler = Handler(Looper.getMainLooper())

    private val periodicSync = object : Runnable {
        override fun run() {
            if (syncClient.isPaired()) runSync()
            handler.postDelayed(this, 60_000L)
        }
    }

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

        recordDb = RecordDb(this)
        syncClient = SyncClient(recordDb)
        fileStore = FileStore(File(filesDir, "cours"), 4L * 1024 * 1024 * 1024)
        fileSync = FileSync(recordDb, fileStore) { json ->
            runOnUiThread {
                webView.evaluateJavascript("window.suiviFileEvent(${JSONObject.quote(json)});", null)
            }
        }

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

    override fun onResume() {
        super.onResume()
        if (syncClient.isPaired()) {
            runSync()
            handler.postDelayed(periodicSync, 60_000L)
        }
    }

    override fun onPause() {
        super.onPause()
        handler.removeCallbacks(periodicSync)
    }

    private fun runSync() {
        Thread {
            val outcome = syncClient.sync()
            runOnUiThread {
                showStatus(outcome.message)
                pendingConflicts.clear()
                if (outcome.conflicts.isNotEmpty()) {
                    val array = JSONArray()
                    outcome.conflicts.forEach { c ->
                        pendingConflicts["${c.type}|${c.id}"] = c
                        array.put(JSONObject()
                            .put("type", c.type)
                            .put("id", c.id)
                            .put("label", c.label)
                            .put("theirs", shortText(c.theirsData))
                            .put("mine", shortText(c.mine)))
                    }
                    webView.evaluateJavascript(
                        "if(window.suiviSyncConflicts)window.suiviSyncConflicts(${JSONObject.quote(array.toString())});",
                        null
                    )
                }
                if (outcome.changed) webView.reload()
            }
        }.start()
    }

    private fun showStatus(message: String) {
        webView.evaluateJavascript(
            "if(window.suiviSyncStatus)window.suiviSyncStatus(${JSONObject.quote(message)});",
            null
        )
    }

    private fun shortText(text: String?): String {
        if (text == null) return "supprimé"
        return if (text.length > 160) text.substring(0, 160) + "…" else text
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
        fun getKv(): String = recordDb.kvAllJson()

        @JavascriptInterface
        fun getRecords(): String = recordDb.activeRecordsJson()

        @JavascriptInterface
        fun post(json: String) {
            val msg = JSONObject(json)
            val args = msg.getJSONArray("args")
            when (msg.getString("method")) {
                "store.set" -> recordDb.kvSet(args.getString(0), args.getString(1))
                "store.delete" -> recordDb.kvDelete(args.getString(0))
                "records.apply" -> recordDb.applyLocal(args.getJSONArray(0))
            }
        }

        @JavascriptInterface
        fun call(id: Int, json: String) {
            Thread {
                val reply = try {
                    val msg = JSONObject(json)
                    val args = msg.getJSONArray("args")
                    val result: Any? = when (msg.getString("method")) {
                        "file.begin" -> { fileStore.begin(args.getString(0), args.getLong(1)); null }
                        "file.chunk" -> { fileStore.chunk(args.getString(0), args.getInt(1), args.getString(2)); null }
                        "file.end" -> { fileStore.end(args.getString(0), args.getLong(1)); null }
                        "file.abort" -> { fileStore.abort(args.getString(0)); null }
                        "file.delete" -> { fileStore.delete(args.getString(0)); null }
                        "file.pull" -> { fileSync.pull(args.getString(0)); null }
                        "file.push" -> { fileSync.push(args.getString(0)); null }
                        "file.open" -> { openStored(args.getString(0), args.getString(1), args.getString(2), if (args.length() > 3) args.getString(3) else "others"); null }
                        "file.export" -> exportStored(args.getString(0), args.getString(1))
                        else -> throw IllegalArgumentException("Méthode inconnue")
                    }
                    JSONObject().put("id", id).put("ok", true).put("result", result ?: JSONObject.NULL)
                } catch (e: Exception) {
                    JSONObject().put("id", id).put("ok", false).put("error", e.message ?: "Erreur")
                }
                runOnUiThread {
                    webView.evaluateJavascript("window.suiviReply($id, ${JSONObject.quote(reply.toString())});", null)
                }
            }.start()
        }

        private fun safeName(name: String): String {
            val cleaned = name.replace(Regex("[^A-Za-z0-9._()-]"), "_").trim()
            return if (cleaned.isEmpty()) "fichier" else cleaned
        }

        private fun mimeOf(name: String): String {
            val ext = name.substringAfterLast('.', "").lowercase()
            return android.webkit.MimeTypeMap.getSingleton().getMimeTypeFromExtension(ext) ?: "application/octet-stream"
        }

        private fun openStored(id: String, name: String, mime: String, target: String) {
            val source = fileStore.finalFileOrThrow(id)
            val dir = File(cacheDir, "shared").apply { mkdirs() }
            val copy = File(dir, safeName(name))
            source.inputStream().use { input -> copy.outputStream().use { output -> input.copyTo(output, 1024 * 1024) } }
            val uri = androidx.core.content.FileProvider.getUriForFile(this@MainActivity, "$packageName.files", copy)
            val base = Intent(Intent.ACTION_VIEW)
                .setDataAndType(uri, mime)
                .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK)
            base.clipData = android.content.ClipData.newRawUri("", uri)
            val intent: Intent = when (target) {
                "wps" -> {
                    val wps = Intent(base).setPackage("cn.wps.moffice_eng")
                    if (wps.resolveActivity(packageManager) == null) {
                        throw IllegalStateException("WPS Office n’est pas installé. Choisis « Autres applications ».")
                    }
                    wps
                }
                "gallery" -> {
                    GALLERY_PACKAGES.map { Intent(base).setPackage(it) }
                        .firstOrNull { it.resolveActivity(packageManager) != null }
                        ?: throw IllegalStateException("Aucune application galerie trouvée. Choisis « Autres applications ».")
                }
                else -> Intent.createChooser(base, "Ouvrir avec")
            }
            runOnUiThread { startActivity(intent) }
        }

        private fun exportStored(id: String, name: String): JSONObject {
            val source = fileStore.finalFileOrThrow(id)
            val safe = safeName(name)
            return if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                val values = ContentValues().apply {
                    put(MediaStore.Downloads.DISPLAY_NAME, safe)
                    put(MediaStore.Downloads.MIME_TYPE, mimeOf(safe))
                    put(MediaStore.Downloads.IS_PENDING, 1)
                }
                val uri = contentResolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, values)
                    ?: throw IllegalStateException("Impossible de créer le fichier.")
                contentResolver.openOutputStream(uri)?.use { output ->
                    source.inputStream().use { input -> input.copyTo(output, 1024 * 1024) }
                }
                values.clear()
                values.put(MediaStore.Downloads.IS_PENDING, 0)
                contentResolver.update(uri, values, null, null)
                JSONObject().put("path", "Téléchargements/$safe")
            } else {
                val folder = getExternalFilesDir(Environment.DIRECTORY_DOWNLOADS) ?: filesDir
                val target = File(folder, safe)
                source.inputStream().use { input -> target.outputStream().use { output -> input.copyTo(output, 1024 * 1024) } }
                JSONObject().put("path", target.absolutePath)
            }
        }

        @JavascriptInterface
        fun isPaired(): Boolean = syncClient.isPaired()

        @JavascriptInterface
        fun syncNow() {
            runOnUiThread { runSync() }
        }

        @JavascriptInterface
        fun pairWithCode(code: String, host: String) {
            Thread {
                val message = syncClient.pairWithCode(code, host)
                runOnUiThread {
                    showStatus(message)
                    if (syncClient.isPaired()) runSync()
                }
            }.start()
        }

        @JavascriptInterface
        fun unpair() {
            syncClient.unpair()
            runOnUiThread { showStatus("PC oublié.") }
        }

        @JavascriptInterface
        fun resolveConflict(type: String, id: String, choice: String) {
            val conflict = pendingConflicts.remove("$type|$id") ?: return
            Thread {
                syncClient.resolve(conflict, choice)
                runOnUiThread { runSync() }
            }.start()
        }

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
