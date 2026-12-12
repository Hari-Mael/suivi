package org.suivi.classe

import android.os.Build
import org.json.JSONArray
import org.json.JSONObject
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.HttpURLConnection
import java.net.InetAddress
import java.net.SocketTimeoutException
import java.net.URL

class SyncClient(private val db: RecordDb) {

    data class Found(val ip: String, val port: Int, val name: String)
    data class Conflict(val type: String, val id: String, val version: Long, val theirsData: String?, val theirsDeleted: Boolean, val label: String, val mine: String)
    data class Outcome(val message: String, val changed: Boolean, val conflicts: List<Conflict>)

    fun isPaired(): Boolean = db.kvGet("sync.token") != null

    fun unpair() {
        db.kvDelete("sync.token")
        db.kvDelete("sync.host")
        db.kvDelete("sync.since")
    }

    fun discover(): List<Found> {
        val found = LinkedHashMap<String, Found>()
        val socket = DatagramSocket()
        try {
            socket.broadcast = true
            socket.soTimeout = 400
            val probe = "SUIVI_DISCOVER".toByteArray(Charsets.UTF_8)
            socket.send(DatagramPacket(probe, probe.size, InetAddress.getByName("255.255.255.255"), 8766))
            val buffer = ByteArray(1024)
            val end = System.currentTimeMillis() + 2500
            while (System.currentTimeMillis() < end) {
                try {
                    val packet = DatagramPacket(buffer, buffer.size)
                    socket.receive(packet)
                    val json = JSONObject(String(packet.data, 0, packet.length, Charsets.UTF_8))
                    val ip = packet.address.hostAddress
                    if (json.optString("app") == "SuiviDeClasse" && ip != null) {
                        found[ip] = Found(ip, json.optInt("port", 8765), json.optString("name", "PC"))
                    }
                } catch (e: SocketTimeoutException) {
                } catch (e: Exception) {
                }
            }
        } finally {
            socket.close()
        }
        return found.values.toList()
    }

    fun pairWithCode(code: String, manualHost: String?): String {
        val target: Found = if (!manualHost.isNullOrBlank()) {
            Found(manualHost.trim(), 8765, "PC")
        } else {
            discover().firstOrNull() ?: return "Aucun PC trouvé sur ce wifi. Vérifie que l'application est ouverte sur le PC, ou saisis son adresse."
        }
        val body = JSONObject().put("code", code).put("name", Build.MODEL ?: "Téléphone").toString()
        val (status, text) = http("POST", "http://${target.ip}:${target.port}/pair", null, body)
        if (status == 403) return "Code incorrect ou expiré."
        if (status != 200) return "Appairage impossible (réponse $status)."
        val token = JSONObject(text).getString("token")
        db.kvSet("sync.token", token)
        db.kvSet("sync.host", "${target.ip}:${target.port}")
        db.kvSet("sync.since", "0")
        return "Appairé avec ${target.name}."
    }

    fun sync(): Outcome {
        val token = db.kvGet("sync.token") ?: return Outcome("Non appairé.", false, emptyList())
        val host = db.kvGet("sync.host") ?: return Outcome("Adresse du PC inconnue.", false, emptyList())
        val since = db.kvGet("sync.since")?.toLongOrNull() ?: 0L

        val request = JSONObject().put("since", since).put("push", db.dirtyPush()).toString()
        val (status, text) = http("POST", "http://$host/sync", token, SyncCrypto.seal(token, request))
        if (status == 401) return Outcome("Appairage expiré : appaire-toi à nouveau.", false, emptyList())
        if (status != 200) return Outcome("PC injoignable pour le moment.", false, emptyList())

        val plain = SyncCrypto.open(token, JSONObject(text).getString("envelope"))
            ?: return Outcome("Réponse du PC illisible.", false, emptyList())
        val response = JSONObject(plain)

        val accepted = response.getJSONArray("accepted")
        for (k in 0 until accepted.length()) {
            val a = accepted.getJSONObject(k)
            db.markAccepted(a.getString("t"), a.getString("i"), a.getLong("v"))
        }

        var changed = false
        val changes = response.getJSONArray("changes")
        for (k in 0 until changes.length()) {
            val c = changes.getJSONObject(k)
            if (db.applyServerIfClean(c.getString("t"), c.getString("i"), optData(c), c.optBoolean("x", false), c.getLong("v"))) {
                changed = true
            }
        }

        val conflicts = mutableListOf<Conflict>()
        val conflictArray = response.getJSONArray("conflicts")
        for (k in 0 until conflictArray.length()) {
            val c = conflictArray.getJSONObject(k)
            val type = c.getString("t")
            val id = c.getString("i")
            val theirs = optData(c)
            conflicts.add(Conflict(type, id, c.getLong("v"), theirs, c.optBoolean("x", false),
                labelOf(type, theirs), summaryOf(db.recordData(type, id))))
        }

        db.kvSet("sync.since", response.getLong("seq").toString())
        val message = if (conflicts.isEmpty()) "Synchronisé." else "${conflicts.size} conflit(s) à résoudre."
        return Outcome(message, changed, conflicts)
    }

    fun resolve(conflict: Conflict, choice: String) {
        if (choice == "theirs") {
            db.applyServer(conflict.type, conflict.id, conflict.theirsData, conflict.theirsDeleted, conflict.version)
        } else {
            db.setVersion(conflict.type, conflict.id, conflict.version)
        }
    }

    private fun optData(obj: JSONObject): String? = if (obj.isNull("d")) null else obj.getString("d")

    private fun labelOf(type: String, data: String?): String {
        if (data == null) return "Élément supprimé ($type)"
        return try {
            val o = JSONObject(data)
            when (type) {
                "student" -> "Élève : ${o.optString("nom")} ${o.optString("pre")}"
                "note" -> "Note : ${o.optString("m")} (${o.optString("v")})"
                else -> "Élément ($type)"
            }
        } catch (e: Exception) {
            "Élément ($type)"
        }
    }

    private fun summaryOf(data: String?): String {
        if (data == null) return "supprimé"
        return if (data.length > 160) data.substring(0, 160) + "…" else data
    }

    private fun http(method: String, url: String, token: String?, body: String?): Pair<Int, String> {
        var connection: HttpURLConnection? = null
        return try {
            connection = URL(url).openConnection() as HttpURLConnection
            connection.requestMethod = method
            connection.connectTimeout = 4000
            connection.readTimeout = 30000
            connection.doInput = true
            if (token != null) connection.setRequestProperty("Authorization", "Bearer $token")
            if (body != null) {
                connection.doOutput = true
                connection.setRequestProperty("Content-Type", "application/json; charset=utf-8")
                connection.outputStream.use { it.write(body.toByteArray(Charsets.UTF_8)) }
            }
            val code = connection.responseCode
            val stream = if (code in 200..299) connection.inputStream else connection.errorStream
            val text = stream?.bufferedReader(Charsets.UTF_8)?.use { it.readText() } ?: ""
            Pair(code, text)
        } catch (e: Exception) {
            Pair(-1, e.message ?: "")
        } finally {
            connection?.disconnect()
        }
    }
}
