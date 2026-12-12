package org.suivi.classe

import android.util.Base64
import java.io.File
import java.io.RandomAccessFile

class FileStore(private val root: File, private val quotaBytes: Long) {

    init {
        root.mkdirs()
    }

    @Synchronized
    fun begin(id: String, size: Long) {
        require(size in 0L..MAX_FILE) { "Fichier trop volumineux (200 Mo maximum)." }
        check(totalBytes() + size <= quotaBytes) { "Limite de stockage de 4 Go atteinte." }
        val part = partFile(id)
        if (part.exists()) part.delete()
        part.createNewFile()
    }

    @Synchronized
    fun chunk(id: String, index: Int, base64: String) {
        require(index >= 0) { "Morceau invalide." }
        val bytes = Base64.decode(base64, Base64.DEFAULT)
        require(bytes.size <= CHUNK) { "Morceau invalide." }
        RandomAccessFile(partFile(id), "rw").use { file ->
            file.seek(index.toLong() * CHUNK)
            file.write(bytes)
        }
    }

    @Synchronized
    fun end(id: String, size: Long) {
        val part = partFile(id)
        check(part.exists()) { "Copie introuvable." }
        check(part.length() == size) { "Copie incomplète." }
        val final = finalFile(id)
        if (final.exists()) final.delete()
        check(part.renameTo(final)) { "Enregistrement impossible." }
    }

    @Synchronized
    fun abort(id: String) {
        partFile(id).delete()
    }

    @Synchronized
    fun delete(id: String) {
        finalFile(id).delete()
    }

    @Synchronized
    fun totalBytes(): Long =
        root.listFiles()?.filter { it.name.endsWith(".bin") }?.sumOf { it.length() } ?: 0L

    private fun safe(id: String): String {
        val cleaned = id.filter { it.isLetterOrDigit() }
        require(cleaned.isNotEmpty()) { "Identifiant invalide." }
        return cleaned
    }

    private fun finalFile(id: String) = File(root, safe(id) + ".bin")

    private fun partFile(id: String) = File(root, safe(id) + ".bin.part")

    companion object {
        const val MAX_FILE = 200L * 1024 * 1024
        const val CHUNK = 1024 * 1024
    }
}
