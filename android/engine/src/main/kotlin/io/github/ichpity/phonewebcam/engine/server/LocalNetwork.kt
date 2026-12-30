package io.github.ichpity.phonewebcam.engine.server

import android.Manifest
import android.content.Context
import android.content.pm.PackageManager
import android.os.Build
import android.os.ParcelFileDescriptor
import android.system.ErrnoException
import android.system.Os
import android.system.OsConstants
import android.util.Log
import java.io.FileDescriptor
import java.io.FileInputStream
import java.net.Inet4Address
import java.net.NetworkInterface
import java.net.Socket
import java.net.SocketException

/** From Android 17 on, PCs in the network can only connect if the user has allowed it. */
internal fun mayUseLocalNetwork(context: Context): Boolean =
    Build.VERSION.SDK_INT < 37 || context.applicationInfo.targetSdkVersion < 37 ||
        context.checkSelfPermission(Manifest.permission.ACCESS_LOCAL_NETWORK) == PackageManager.PERMISSION_GRANTED

/** The addresses of this phone in Wi-Fi, in its own hotspot and at a network cable, but not in the mobile network. */
internal fun localAddresses(): List<String> = try {
    NetworkInterface.getNetworkInterfaces()?.asSequence().orEmpty()
        .filter { it.isUp && it.supportsMulticast() && !it.isLoopback && !it.isPointToPoint }
        .flatMap { it.inetAddresses.asSequence() }
        .filter { it is Inet4Address && !it.isLinkLocalAddress }
        .mapNotNull { it.hostAddress }
        .toList()
} catch (e: SocketException) {
    Log.w(TAG, "Cannot read the addresses: ${e.javaClass.simpleName}")
    emptyList()
}

/** Keeps data that cannot be sent yet out of the buffers of the system, where it would only get old. */
internal fun keepBuffersShort(socket: Socket) {
    try {
        if (Build.VERSION.SDK_INT >= 29) {
            ParcelFileDescriptor.fromSocket(socket).use { limitUnsent(it.fileDescriptor) }
        } else {
            // There, a ParcelFileDescriptor would close the socket. The stream shares its descriptor instead.
            (socket.getInputStream() as? FileInputStream)?.let { limitUnsent(it.fd) }
        }
    } catch (e: ErrnoException) {
        Log.w(TAG, "Cannot limit the send buffer: ${e.message}")
    }
}

private fun limitUnsent(socket: FileDescriptor) =
    Os.setsockoptInt(socket, OsConstants.IPPROTO_TCP, TCP_NOTSENT_LOWAT, MOST_UNSENT_BYTES)

/** From the headers of Linux. */
private const val TCP_NOTSENT_LOWAT = 25
private const val MOST_UNSENT_BYTES = 32 * 1024
