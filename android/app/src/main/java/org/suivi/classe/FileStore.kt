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
        reserve(size)
        val part = partFile(id)
        if (part.exists()) part.delete()
        part.createNewFile()
    }

    @Synchronized
    fun resume(id: String, size: Long) {
        require(size in 0L..MAX_FILE) { "Fichier trop volumineux (200 Mo maximum)." }
        if (!partFile(id).exists() && !finalFile(id).exists()) partFile(id).createNewFile()
    }

    @Synchronized
    fun reserve(size: Long) {
        require(size in 0L..MAX_FILE) { "Fichier trop volumineux (200 Mo maximum)." }
        check(totalBytes() + size <= quotaBytes) { "Limite de stockage de 4 Go atteinte." }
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
    fun partLength(id: String): Long = partFile(id).let { if (it.exists()) it.length() else 0L }

    @Synchronized
    fun truncatePart(id: String, length: Long) {
        val part = partFile(id)
        if (part.exists()) RandomAccessFile(part, "rw").use { it.setLength(length) }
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
    fun hasFinal(id: String): Boolean = finalFile(id).exists()

    @Synchronized
    fun finalFileOrThrow(id: String): File {
        val file = finalFile(id)
        check(file.exists()) { "Fichier absent de ce téléphone." }
        return file
    }

    @Synchronized
    fun finalSize(id: String): Long = finalFile(id).let { if (it.exists()) it.length() else 0L }

    @Synchronized
    fun readChunk(id: String, index: Int): String {
        val final = finalFile(id)
        check(final.exists()) { "Fichier introuvable." }
        RandomAccessFile(final, "r").use { file ->
            val position = index.toLong() * CHUNK
            require(index >= 0 && position < file.length()) { "Morceau hors limites." }
            file.seek(position)
            val length = minOf(CHUNK.toLong(), file.length() - position).toInt()
            val buffer = ByteArray(length)
            file.readFully(buffer)
            return Base64.encodeToString(buffer, Base64.NO_WRAP)
        }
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
