package io.github.ichpity.phonewebcam.engine.server

import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import android.util.Log
import java.security.GeneralSecurityException
import java.security.KeyPairGenerator
import java.security.KeyStore
import java.security.PrivateKey
import java.security.Signature
import java.security.spec.ECGenParameterSpec
import javax.security.auth.x500.X500Principal

private const val KEY_STORE = "AndroidKeyStore"
private const val ALIAS = "phone-webcam"

/**
 * Loads the certificate by which PCs recognize this phone, or creates it the first time. The key never leaves the key
 * store of the system.
 *
 * @throws GeneralSecurityException if the key store does not work
 */
internal fun loadIdentity(): KeyStore {
    val store = KeyStore.getInstance(KEY_STORE).apply { load(null) }
    if (!store.isUsable()) {
        store.deleteEntry(ALIAS)
        createKey()
        if (!store.isUsable()) throw GeneralSecurityException("The new key does not work")
    }
    return store
}

/** A key can become useless, for example through a faulty system update. */
private fun KeyStore.isUsable(): Boolean = try {
    val key = getKey(ALIAS, null) as? PrivateKey
    key != null && Signature.getInstance("SHA256withECDSA").run {
        initSign(key)
        update(0)
        sign()
        true
    }
} catch (e: GeneralSecurityException) {
    Log.w(TAG, "The key of this phone does not work any more: ${e.javaClass.simpleName}")
    false
}

private fun createKey() {
    val parameters = KeyGenParameterSpec.Builder(ALIAS, KeyProperties.PURPOSE_SIGN)
        .setAlgorithmParameterSpec(ECGenParameterSpec("secp256r1"))
        // TLS calculates the digest itself in some versions of Android and leaves it to the key store in others.
        .setDigests(
            KeyProperties.DIGEST_NONE, KeyProperties.DIGEST_SHA256, KeyProperties.DIGEST_SHA384, KeyProperties.DIGEST_SHA512,
        )
        .setCertificateSubject(X500Principal("CN=Phone Webcam"))
        .build()
    KeyPairGenerator.getInstance(KeyProperties.KEY_ALGORITHM_EC, KEY_STORE).run {
        initialize(parameters)
        generateKeyPair()
    }
}
