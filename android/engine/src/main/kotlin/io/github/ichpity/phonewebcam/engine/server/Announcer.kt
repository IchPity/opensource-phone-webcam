package io.github.ichpity.phonewebcam.engine.server

import android.content.Context
import android.net.nsd.NsdManager
import android.net.nsd.NsdServiceInfo
import android.net.wifi.WifiManager
import android.os.Handler
import android.util.Log

/** How PCs find this phone in the network, see "Discovery over Wi-Fi" in protocol/PROTOCOL.md. */
internal data class Announcement(val name: String, val port: Int, val id: String, val pairingTag: String?)

/** Makes the phone known in the network. Belongs to the thread of [handler]. */
internal class Announcer(context: Context, private val handler: Handler) {
    private val discovery = context.getSystemService(NsdManager::class.java)

    /** Without it many phones do not hear the questions of the PCs. */
    private val multicast = context.getSystemService(WifiManager::class.java)?.createMulticastLock("phone-webcam:discovery")
        ?.apply { setReferenceCounted(false) }

    private var wanted: Announcement? = null
    private var current: Registration? = null

    /** Announces this from now on, or nothing. */
    fun announce(announcement: Announcement?) {
        if (announcement == wanted) return
        wanted = announcement
        if (announcement != null) multicast?.acquire() else multicast?.release()
        // A change is only possible by taking back the old announcement first.
        current?.end() ?: register()
    }

    private fun register() {
        val announcement = wanted ?: return
        if (current != null) return
        val registration = Registration()
        try {
            discovery.registerService(describe(announcement), NsdManager.PROTOCOL_DNS_SD, registration)
            current = registration
        } catch (e: RuntimeException) {
            Log.w(TAG, "Cannot announce the phone: ${e.javaClass.simpleName}")
            tryLater()
        }
    }

    private fun describe(announcement: Announcement) = NsdServiceInfo().apply {
        serviceName = announcement.name.takeBytes(LONGEST_NAME)
        serviceType = "_phonewebcam._tcp"
        port = announcement.port
        setAttribute("v", "1")
        setAttribute("id", announcement.id)
        announcement.pairingTag?.let { setAttribute("pt", it) }
    }

    private fun tryLater() {
        handler.postDelayed(::register, RETRY_MS)
    }

    private inner class Registration : NsdManager.RegistrationListener {
        private var isRegistered = false
        private var isEnding = false

        fun end() {
            if (isEnding) return
            isEnding = true
            if (isRegistered) discovery.unregisterService(this)
        }

        override fun onServiceRegistered(info: NsdServiceInfo) {
            handler.post {
                isRegistered = true
                if (isEnding) discovery.unregisterService(this)
            }
        }

        override fun onRegistrationFailed(info: NsdServiceInfo, error: Int) {
            Log.w(TAG, "Cannot announce the phone: error $error")
            handler.post {
                current = null
                tryLater()
            }
        }

        override fun onServiceUnregistered(info: NsdServiceInfo) = replace()

        override fun onUnregistrationFailed(info: NsdServiceInfo, error: Int) = replace()

        private fun replace() {
            handler.post {
                current = null
                register()
            }
        }
    }

    private companion object {
        /** In bytes, a limit of DNS. */
        const val LONGEST_NAME = 63
        const val RETRY_MS = 5000L
    }
}

/** Cuts off the end without splitting a character. */
internal fun String.takeBytes(limit: Int): String {
    var end = length
    while (substring(0, end).encodeToByteArray().size > limit) end = offsetByCodePoints(end, -1)
    return substring(0, end)
}
