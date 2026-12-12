package org.suivi.classe

import android.util.Base64
import java.security.SecureRandom
import javax.crypto.Cipher
import javax.crypto.Mac
import javax.crypto.spec.IvParameterSpec
import javax.crypto.spec.SecretKeySpec

object SyncCrypto {

    private fun hmac(key: ByteArray, data: ByteArray): ByteArray {
        val mac = Mac.getInstance("HmacSHA256")
        mac.init(SecretKeySpec(key, "HmacSHA256"))
        return mac.doFinal(data)
    }

    private fun deriveKeys(token: String): Pair<ByteArray, ByteArray> {
        val tokenBytes = token.toByteArray(Charsets.UTF_8)
        val encKey = hmac(tokenBytes, "suivi-enc-v1".toByteArray(Charsets.UTF_8))
        val macKey = hmac(tokenBytes, "suivi-mac-v1".toByteArray(Charsets.UTF_8))
        return Pair(encKey, macKey)
    }

    fun seal(token: String, plain: String): String {
        val (encKey, macKey) = deriveKeys(token)
        val iv = ByteArray(16)
        SecureRandom().nextBytes(iv)
        val cipher = Cipher.getInstance("AES/CBC/PKCS5Padding")
        cipher.init(Cipher.ENCRYPT_MODE, SecretKeySpec(encKey, "AES"), IvParameterSpec(iv))
        val body = iv + cipher.doFinal(plain.toByteArray(Charsets.UTF_8))
        val mac = hmac(macKey, body)
        return Base64.encodeToString(body + mac, Base64.NO_WRAP)
    }

    fun open(token: String, envelope: String): String? {
        val all = try {
            Base64.decode(envelope, Base64.NO_WRAP)
        } catch (e: IllegalArgumentException) {
            return null
        }
        if (all.size < 64) return null
        val (encKey, macKey) = deriveKeys(token)
        val bodyLength = all.size - 32
        val body = all.copyOfRange(0, bodyLength)
        val mac = all.copyOfRange(bodyLength, all.size)
        if (!hmac(macKey, body).contentEquals(mac)) return null
        val iv = body.copyOfRange(0, 16)
        val cipherText = body.copyOfRange(16, bodyLength)
        val cipher = Cipher.getInstance("AES/CBC/PKCS5Padding")
        cipher.init(Cipher.DECRYPT_MODE, SecretKeySpec(encKey, "AES"), IvParameterSpec(iv))
        return String(cipher.doFinal(cipherText), Charsets.UTF_8)
    }
}
