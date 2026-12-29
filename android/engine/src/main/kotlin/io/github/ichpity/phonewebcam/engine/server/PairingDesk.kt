package io.github.ichpity.phonewebcam.engine.server

import io.github.ichpity.phonewebcam.engine.PairingRequest
import io.github.ichpity.phonewebcam.protocol.Fingerprint
import io.github.ichpity.phonewebcam.protocol.QrCode
import java.util.concurrent.ScheduledExecutorService
import java.util.concurrent.ScheduledFuture
import java.util.concurrent.TimeUnit

/**
 * Where PCs queue up for pairing: only while the app is on the screen, and one at a time.
 *
 * Everything runs under the lock of the server.
 */
internal class PairingDesk(
    private val lock: Any,
    private val timers: ScheduledExecutorService,
    private val onChanged: (request: PairingRequest?, invitation: QrCode.Invitation?) -> Unit,
) {
    private var appVisible = false
    private var visitor: PcConnection? = null
    private var request: PairingRequest? = null
    private var invitation: QrCode.Invitation? = null
    private var invitationTimeout: ScheduledFuture<*>? = null

    val hasInvitation: Boolean get() = invitation != null

    fun setAppVisible(visible: Boolean) = synchronized(lock) { appVisible = visible }

    /** Returns false if [connection] has to come back later. */
    fun enter(connection: PcConnection): Boolean {
        if (!appVisible || (visitor != null && visitor !== connection)) return false
        visitor = connection
        show(null)
        return true
    }

    /** Shows the code to the user, who answers with [answer]. */
    fun ask(connection: PcConnection, request: PairingRequest) {
        if (visitor === connection) show(request)
    }

    fun answer(allow: Boolean) {
        synchronized(lock) { if (request != null) visitor?.answerPairing(allow) }
    }

    fun leave(connection: PcConnection) {
        if (visitor !== connection) return
        visitor = null
        show(null)
    }

    /** Waits for the PC of a scanned QR code, or for nobody. */
    fun expect(invitation: QrCode.Invitation?) {
        synchronized(lock) {
            invitationTimeout?.cancel(false)
            invitationTimeout = invitation?.let { timers.schedule({ forget(it) }, INVITATION_MINUTES, TimeUnit.MINUTES) }
            this.invitation = invitation
            onChanged(request, invitation)
        }
    }

    /** Returns the invitation if it is meant for this PC and [isProven]. It is only good for one time. */
    fun takeInvitation(pc: Fingerprint, isProven: (QrCode.Invitation) -> Boolean): QrCode.Invitation? =
        invitation?.takeIf { it.pc == pc && isProven(it) }?.also { expect(null) }

    private fun forget(expired: QrCode.Invitation) {
        synchronized(lock) { if (invitation === expired) expect(null) }
    }

    private fun show(request: PairingRequest?) {
        if (request == this.request) return
        this.request = request
        onChanged(request, invitation)
    }

    private companion object {
        const val INVITATION_MINUTES = 5L
    }
}
