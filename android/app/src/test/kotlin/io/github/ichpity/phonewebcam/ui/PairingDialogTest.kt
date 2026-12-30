package io.github.ichpity.phonewebcam.ui

import android.Manifest
import android.app.Application
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.runtime.snapshots.Snapshot
import androidx.compose.ui.semantics.SemanticsActions
import androidx.compose.ui.test.assertIsDisplayed
import androidx.compose.ui.test.assertIsEnabled
import androidx.compose.ui.test.assertIsNotEnabled
import androidx.compose.ui.test.click
import androidx.compose.ui.test.junit4.v2.createComposeRule
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.performTouchInput
import androidx.test.core.app.ApplicationProvider
import androidx.test.espresso.Espresso
import io.github.ichpity.phonewebcam.R
import io.github.ichpity.phonewebcam.engine.Link
import io.github.ichpity.phonewebcam.engine.PairingRequest
import org.junit.Assert.assertEquals
import org.junit.Before
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.Shadows.shadowOf

@RunWith(RobolectricTestRunner::class)
class PairingDialogTest {
    @get:Rule
    val compose = createComposeRule()

    private val office = PairingRequest("Office PC", "048213", Link.WIFI)

    /** Calls itself the same, so only the code tells it apart. */
    private val stranger = PairingRequest("Office PC", "917350", Link.WIFI)

    private val app: Application = ApplicationProvider.getApplicationContext()
    private var request by mutableStateOf(office)
    private val answers = mutableListOf<Pair<PairingRequest, Boolean>>()

    @Before
    fun show() {
        // Android grants this one when the app is installed.
        shadowOf(app).grantPermissions(Manifest.permission.HIDE_OVERLAY_WINDOWS)
        compose.mainClock.autoAdvance = false
        compose.setContent {
            PhoneWebcamTheme { PairingDialog(request) { request, allow -> answers += request to allow } }
        }
        compose.mainClock.advanceTimeByFrame()
    }

    @Test
    fun buttonsReactOnlyAfterAMoment() {
        compose.mainClock.advanceTimeBy(PAIRING_DELAY_MILLIS - 100)
        button(R.string.allow).assertIsNotEnabled().performTouchInput { click() }
        button(R.string.deny).assertIsNotEnabled()
        assertEquals(emptyList<Any>(), answers)

        waitForButtons()
        button(R.string.allow).assertIsEnabled().performTouchInput { click() }
        assertEquals(listOf(office to true), answers)
    }

    @Test
    fun denies() {
        waitForButtons()
        button(R.string.deny).performTouchInput { click() }
        assertEquals(listOf(office to false), answers)
    }

    @Test
    fun goingBackDenies() {
        Espresso.pressBack()
        assertEquals(listOf(office to false), answers)
    }

    @Test
    fun anotherRequestStartsAnew() {
        waitForButtons()
        ask(stranger)
        compose.onNodeWithText("917 350").assertIsDisplayed()
        button(R.string.allow).assertIsNotEnabled().performTouchInput { click() }
        assertEquals(emptyList<Any>(), answers)

        waitForButtons()
        button(R.string.allow).performTouchInput { click() }
        assertEquals(listOf(stranger to true), answers)
    }

    @Test
    fun aRequestThatChangesUnderTheFingerIsNotAllowed() {
        waitForButtons()
        button(R.string.allow).performTouchInput { down(center) }
        ask(stranger)
        button(R.string.allow).performTouchInput { up() }
        compose.mainClock.advanceTimeBy(1000)
        assertEquals(emptyList<Any>(), answers)
    }

    @Test
    fun theAnswerIsForTheRequestOnTheScreen() {
        waitForButtons()
        val tap = button(R.string.allow).fetchSemanticsNode().config[SemanticsActions.OnClick].action!!
        compose.runOnUiThread {
            // The other code has not been drawn yet when the tap arrives.
            request = stranger
            tap()
        }
        assertEquals(listOf(office to true), answers)
    }

    /** Another PC asks, and its code is on the screen. */
    private fun ask(other: PairingRequest) {
        compose.runOnUiThread {
            request = other
            Snapshot.sendApplyNotifications()
        }
        compose.mainClock.advanceTimeByFrame()
        compose.mainClock.advanceTimeByFrame()
    }

    private fun waitForButtons() = compose.mainClock.advanceTimeBy(PAIRING_DELAY_MILLIS + 100)

    private fun button(text: Int) = compose.onNodeWithText(app.getString(text))
}
