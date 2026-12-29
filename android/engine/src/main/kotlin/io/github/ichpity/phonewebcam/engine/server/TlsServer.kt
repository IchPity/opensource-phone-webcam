package io.github.ichpity.phonewebcam.engine.server

import android.annotation.SuppressLint
import io.github.ichpity.phonewebcam.protocol.Fingerprint
import java.net.Socket
import java.security.KeyStore
import java.security.cert.X509Certificate
import javax.net.ssl.KeyManagerFactory
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLEngine
import javax.net.ssl.SSLSocket
import javax.net.ssl.SSLSocketFactory
import javax.net.ssl.X509ExtendedTrustManager

/** Speaks TLS with the only certificate in a key store, and tells PCs apart by the fingerprint of their certificate. */
internal class TlsServer(keyStore: KeyStore, password: CharArray?) {
    val fingerprint = Fingerprint.of(keyStore.getCertificate(keyStore.aliases().nextElement()).encoded)

    private val sockets: SSLSocketFactory = SSLContext.getInstance("TLS").run {
        val keys = KeyManagerFactory.getInstance(KeyManagerFactory.getDefaultAlgorithm())
        keys.init(keyStore, password)
        init(keys.keyManagers, arrayOf(AnyCertificate), null)
        socketFactory
    }

    /** Adds TLS to an accepted connection. The handshake is still to be done. */
    fun wrap(socket: Socket): SSLSocket =
        (sockets.createSocket(socket, socket.inetAddress.hostAddress, socket.port, true) as SSLSocket).apply {
            useClientMode = false
            needClientAuth = true
            enabledProtocols = supportedProtocols.filter { it == "TLSv1.3" || it == "TLSv1.2" }.toTypedArray()
        }

    /** A PC is trusted if its fingerprint is paired. The handshake only proves that it owns the certificate. */
    @SuppressLint("CustomX509TrustManager", "TrustAllX509TrustManager")
    private object AnyCertificate : X509ExtendedTrustManager() {
        override fun checkClientTrusted(chain: Array<X509Certificate>, authType: String) = Unit
        override fun checkClientTrusted(chain: Array<X509Certificate>, authType: String, socket: Socket) = Unit
        override fun checkClientTrusted(chain: Array<X509Certificate>, authType: String, engine: SSLEngine) = Unit
        override fun checkServerTrusted(chain: Array<X509Certificate>, authType: String) = notAClient()
        override fun checkServerTrusted(chain: Array<X509Certificate>, authType: String, socket: Socket) = notAClient()
        override fun checkServerTrusted(chain: Array<X509Certificate>, authType: String, engine: SSLEngine) = notAClient()
        override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()

        private fun notAClient(): Nothing = throw UnsupportedOperationException("The phone never connects to anyone")
    }
}
