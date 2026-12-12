package org.suivi.classe

import org.json.JSONObject
import java.net.HttpURLConnection
import java.net.URL

class FileSync(
    private val db: RecordDb,
    private val files: FileStore,
    private val emit: (String) -> Unit
) {

    fun pull(id: String) {
        Thread { runPull(id) }.start()
    }

    fun push(id: String) {
        Thread { runPush(id) }.start()
    }

    private fun event(op: String, id: String, kind: String, done: Long = 0L, total: Long = 0L, message: String? = null) {
        val json = JSONObject().put("id", id).put("op", op).put("kind", kind).put("done", done).put("total", total)
        if (message != null) json.put("message", message)
        emit(json.toString())
    }

    private fun runPull(id: String) {
        val token = db.kvGet("sync.token")
        val host = db.kvGet("sync.host")
        if (token == null || host == null) {
            event("pull", id, "error", message = "Appareil non appairé.")
            return
        }
        try {
            val status = open(token, call("GET", host, "/file/status?id=$id", token, null))
            if (!status.getBoolean("complete")) {
                event("pull", id, "error", message = "Le fichier n’est pas encore prêt sur le PC.")
                return
            }
            val size = status.getLong("size")
            if (files.hasFinal(id)) {
                event("pull", id, "done", size, size)
                return
            }
            files.reserve(size)
            files.resume(id, size)
            val chunk = FileStore.CHUNK.toLong()
            val start = files.partLength(id) / chunk
            files.truncatePart(id, start * chunk)
            val total = (size + chunk - 1) / chunk
            var index = start
            while (index < total) {
                val i = index
                val data = retry { open(token, call("GET", host, "/file/chunk?id=$id&index=$i", token, null)).getString("d") }
                files.chunk(id, i.toInt(), data)
                index++
                event("pull", id, "progress", minOf(index * chunk, size), size)
            }
            files.end(id, size)
            event("pull", id, "done", size, size)
        } catch (e: Exception) {
            event("pull", id, "error", message = e.message ?: "erreur")
        }
    }

    private fun runPush(id: String) {
        val token = db.kvGet("sync.token")
        val host = db.kvGet("sync.host")
        if (token == null || host == null) {
            event("push", id, "error", message = "Appareil non appairé.")
            return
        }
        try {
            if (!files.hasFinal(id)) {
                event("push", id, "error", message = "Fichier absent de ce téléphone.")
                return
            }
            val size = files.finalSize(id)
            val remote = open(token, call("GET", host, "/file/status?id=$id", token, null))
            if (remote.getBoolean("complete")) {
                event("push", id, "done", size, size)
                return
            }
            call("POST", host, "/file/begin?id=$id&size=$size", token, null)
            val chunk = FileStore.CHUNK.toLong()
            val total = (size + chunk - 1) / chunk
            var index = remote.getLong("bytes") / chunk
            while (index < total) {
                val i = index
                val data = files.readChunk(id, i.toInt())
                val envelope = SyncCrypto.seal(token, JSONObject().put("d", data).toString())
                retry { call("POST", host, "/file/chunk?id=$id&index=$i", token, envelope) }
                index++
                event("push", id, "progress", minOf(index * chunk, size), size)
            }
            call("POST", host, "/file/end?id=$id&size=$size", token, null)
            event("push", id, "done", size, size)
        } catch (e: Exception) {
            event("push", id, "error", message = e.message ?: "erreur")
        }
    }

    private fun open(token: String, text: String): JSONObject {
        val envelope = JSONObject(text).getString("envelope")
        val plain = SyncCrypto.open(token, envelope) ?: throw IllegalStateException("réponse illisible")
        return JSONObject(plain)
    }

    private fun call(method: String, host: String, path: String, token: String, body: String?): String {
        val (code, text) = http(method, "http://$host$path", token, body)
        if (code == 401) throw IllegalStateException("appairage expiré")
        if (code !in 200..299) throw IllegalStateException("PC injoignable (réponse $code)")
        return text
    }

    private fun <T> retry(block: () -> T): T {
        var last: Exception? = null
        for (attempt in 1..4) {
            try {
                return block()
            } catch (e: Exception) {
                last = e
                Thread.sleep(1500L * attempt)
            }
        }
        throw last ?: IllegalStateException("échec")
    }

    private fun http(method: String, url: String, token: String, body: String?): Pair<Int, String> {
        var connection: HttpURLConnection? = null
        return try {
            connection = URL(url).openConnection() as HttpURLConnection
            connection.requestMethod = method
            connection.connectTimeout = 5000
            connection.readTimeout = 60000
            connection.doInput = true
            connection.setRequestProperty("Authorization", "Bearer $token")
            if (body != null) {
                connection.doOutput = true
                connection.setRequestProperty("Content-Type", "text/plain; charset=utf-8")
                connection.outputStream.use { it.write(body.toByteArray(Charsets.UTF_8)) }
            }
            val code = connection.responseCode
            val stream = if (code in 200..299) connection.inputStream else connection.errorStream
            val text = stream?.bufferedReader(Charsets.UTF_8)?.use { it.readText() } ?: ""
            Pair(code, text)
        } catch (e: Exception) {
            Pair(-1, e.message ?: "réseau indisponible")
        } finally {
            connection?.disconnect()
        }
    }
}
