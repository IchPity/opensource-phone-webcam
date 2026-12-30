package io.github.ichpity.phonewebcam.engine.server

import android.net.nsd.NsdManager
import android.net.nsd.NsdServiceInfo
import android.os.Handler
import android.os.HandlerThread
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import io.github.ichpity.phonewebcam.engine.picture.waitUntil
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Test
import org.junit.runner.RunWith
import java.util.concurrent.CopyOnWriteArraySet
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit
import kotlin.random.Random

/** Announces the phone in the network of the phone and looks for it there, like a PC does. */
@RunWith(AndroidJUnit4::class)
class AnnouncerTest {
    private val context = InstrumentationRegistry.getInstrumentation().targetContext
    private val discovery = context.getSystemService(NsdManager::class.java)
    private val thread = HandlerThread("announcer").apply { start() }
    private val handler = Handler(thread.looper)
    private val announcer = Announcer(context, handler)
    private val name = "Test ${Random.nextInt(100_000)}"

    /** The names of all phones that can be found right now. */
    private val found = CopyOnWriteArraySet<String>()

    private val listener = object : NsdManager.DiscoveryListener {
        override fun onServiceFound(info: NsdServiceInfo) { found += info.serviceName }
        override fun onServiceLost(info: NsdServiceInfo) { found -= info.serviceName }
        override fun onDiscoveryStarted(type: String) = Unit
        override fun onDiscoveryStopped(type: String) = Unit
        override fun onStartDiscoveryFailed(type: String, error: Int) = Unit
        override fun onStopDiscoveryFailed(type: String, error: Int) = Unit
    }

    private fun announce(tag: String?) = Announcement(name, 47653, "0123456789abcdef", tag).let { handler.post { announcer.announce(it) } }

    /** Returns what the network says about the phone, or null. */
    @Suppress("DEPRECATION")
    private fun resolve(): NsdServiceInfo? {
        var result: NsdServiceInfo? = null
        val done = CountDownLatch(1)
        val question = NsdServiceInfo().apply {
            serviceName = name
            serviceType = TYPE
        }
        discovery.resolveService(
            question,
            object : NsdManager.ResolveListener {
                override fun onServiceResolved(info: NsdServiceInfo) {
                    result = info
                    done.countDown()
                }

                override fun onResolveFailed(info: NsdServiceInfo, error: Int) = done.countDown()
            },
        )
        done.await(5, TimeUnit.SECONDS)
        return result
    }

    private fun NsdServiceInfo.text(key: String) = attributes[key]?.decodeToString()

    @After
    fun stop() {
        handler.post { announcer.announce(null) }
        thread.quitSafely()
    }

    @Test
    fun aPcFindsThePhoneAndAlwaysTheLatestTag() {
        discovery.discoverServices(TYPE, NsdManager.PROTOCOL_DNS_SD, listener)
        try {
            announce(null)
            waitUntil("the phone is found", 30_000) { name in found }
            val info = resolve()!!
            assertEquals(47653, info.port)
            assertEquals("1", info.text("v"))
            assertEquals("0123456789abcdef", info.text("id"))
            assertEquals(null, info.text("pt"))

            // A scanned code comes and goes quickly.
            for (tag in listOf("a", null, "b", null, "c")) announce(tag)
            waitUntil("the latest tag", 30_000) { resolve()?.text("pt") == "c" }

            handler.post { announcer.announce(null) }
            waitUntil("nobody finds the phone any more", 30_000) { found.none { it.startsWith(name) } }
        } finally {
            discovery.stopServiceDiscovery(listener)
        }
    }

    private companion object {
        const val TYPE = "_phonewebcam._tcp"
    }
}
