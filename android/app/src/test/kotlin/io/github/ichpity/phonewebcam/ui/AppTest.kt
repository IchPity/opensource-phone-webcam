package io.github.ichpity.phonewebcam.ui

import android.Manifest
import android.app.Application
import android.content.Context
import android.provider.Settings
import android.view.WindowManager
import android.view.accessibility.AccessibilityManager
import androidx.activity.ComponentActivity
import androidx.activity.compose.LocalActivityResultRegistryOwner
import androidx.activity.result.ActivityResultRegistry
import androidx.activity.result.ActivityResultRegistryOwner
import androidx.activity.result.contract.ActivityResultContract
import androidx.annotation.StringRes
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.ui.semantics.SemanticsActions
import androidx.compose.ui.test.assertCountEquals
import androidx.compose.ui.test.assertIsDisplayed
import androidx.compose.ui.test.assertIsNotEnabled
import androidx.compose.ui.test.assertIsOff
import androidx.compose.ui.test.assertIsOn
import androidx.compose.ui.test.assertIsSelected
import androidx.compose.ui.test.click
import androidx.compose.ui.test.hasAnyAncestor
import androidx.compose.ui.test.hasClickAction
import androidx.compose.ui.test.hasText
import androidx.compose.ui.test.isDialog
import androidx.compose.ui.test.isSelectable
import androidx.compose.ui.test.isToggleable
import androidx.compose.ui.test.junit4.v2.createAndroidComposeRule
import androidx.compose.ui.test.onAllNodesWithText
import androidx.compose.ui.test.onNodeWithContentDescription
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.onRoot
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performScrollTo
import androidx.compose.ui.test.performSemanticsAction
import androidx.compose.ui.test.performTouchInput
import androidx.core.app.ActivityOptionsCompat
import androidx.test.core.app.ApplicationProvider
import io.github.ichpity.phonewebcam.R
import io.github.ichpity.phonewebcam.engine.EngineState
import io.github.ichpity.phonewebcam.engine.Link
import io.github.ichpity.phonewebcam.engine.PairingRequest
import io.github.ichpity.phonewebcam.fake.DemoStates
import io.github.ichpity.phonewebcam.fake.FakeWebcamEngine
import io.github.ichpity.phonewebcam.protocol.Framing
import io.github.ichpity.phonewebcam.protocol.MicrophoneState
import io.github.ichpity.phonewebcam.protocol.Orientation
import io.github.ichpity.phonewebcam.protocol.Position
import io.github.ichpity.phonewebcam.protocol.StreamProblem
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.Shadows.shadowOf
import org.robolectric.annotation.Config

/** The whole user interface with a webcam that is only played. */
@RunWith(RobolectricTestRunner::class)
class AppTest {
    @get:Rule
    val compose = createAndroidComposeRule<ComponentActivity>()

    private val app: Application = ApplicationProvider.getApplicationContext()
    private val permissions = AnsweredPermissions(app)
    private lateinit var engine: FakeWebcamEngine
    private val state get() = engine.state.value

    /** Android grants this one when the app is installed. */
    @Before
    fun grantInstallPermission() = shadowOf(app).grantPermissions(Manifest.permission.HIDE_OVERLAY_WINDOWS)

    private fun show(start: EngineState, firstStart: Boolean = false) {
        engine = FakeWebcamEngine(start)
        val memory = Memory(app).apply { welcomed = !firstStart }
        compose.setContent {
            CompositionLocalProvider(LocalActivityResultRegistryOwner provides permissions) {
                PhoneWebcamTheme { PhoneWebcamApp(engine, memory) }
            }
        }
    }

    @Test
    fun theFirstStartAsksForWhatIsNeeded() {
        show(DemoStates.off, firstStart = true)
        tap(R.string.welcome_continue)
        assertEquals(listOf(Manifest.permission.CAMERA, Manifest.permission.POST_NOTIFICATIONS), permissions.asked)
        text(R.string.off_title).assertIsDisplayed()

        tap(R.string.switch_on)
        assertTrue(state.on)
        text(R.string.ready_title).assertIsDisplayed()
    }

    @Test
    fun whoDeniesTheCameraIsAskedAgainAndShownTheWay() {
        permissions.allow = false
        show(DemoStates.off, firstStart = true)
        tap(R.string.welcome_continue)
        text(R.string.off_title).assertIsDisplayed()

        tap(R.string.switch_on)
        assertFalse(state.on)
        tap(R.string.open_settings)
        assertEquals(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, shadowOf(app).nextStartedActivity.action)
    }

    @Test
    fun switchesOffWhileLive() {
        show(DemoStates.live)
        text(R.string.live_title).assertIsDisplayed()
        textWithPc(R.string.live_text).assertIsDisplayed()
        tap(R.string.switch_off)
        assertFalse(state.on)
        text(R.string.off_title).assertIsDisplayed()
    }

    @Test
    fun choosesThePosition() {
        show(DemoStates.live)
        option(R.string.position_right).performScrollTo().performClick().assertIsSelected()
        assertEquals(Orientation.RIGHT, state.settings.orientation)
        compose.onNode(hasText(app.getString(R.string.position_level))).performScrollTo().performClick()
        assertEquals(Orientation.LEVEL, state.settings.orientation)
        compose.onNode(hasText(app.getString(R.string.framing_blur))).performScrollTo().performClick()
        assertEquals(Framing.BLUR, state.settings.framing)
        text(R.string.framing_blur_text).assertExists()
    }

    @Test
    fun straightensInSmallSteps() {
        show(DemoStates.live)
        text(R.string.reset).assertDoesNotExist()
        repeat(3) { option(R.string.straighten_more).performScrollTo().performClick() }
        assertEquals(1.5, state.settings.tilt, 0.0)
        option(R.string.straighten_less).performClick()
        assertEquals(1.0, state.settings.tilt, 0.0)

        val dial = option(R.string.straighten)
        dial.performSemanticsAction(SemanticsActions.SetProgress) { it(-60f) }
        assertEquals(-45.0, state.settings.tilt, 0.0)
        option(R.string.straighten_less).assertIsNotEnabled()

        tap(R.string.reset)
        assertEquals(0.0, state.settings.tilt, 0.0)
    }

    @Test
    fun aMirroredPictureTurnsTheWayTheButtonSays() {
        val live = DemoStates.live
        show(live.copy(settings = live.settings.copy(mirror = true)))
        option(R.string.straighten_more).performScrollTo().performClick()
        assertEquals("mirroring comes last and turns the other way", -0.5, state.settings.tilt, 0.0)
        compose.onNodeWithText(app.getString(R.string.degrees, 0.5f.shortText())).assertIsDisplayed()
    }

    @Test
    fun aPhoneThatLiesFlatAsksForTheSide() {
        show(DemoStates.live)
        engine.play { copy(position = Position.FLAT, angle = null) }
        waitForHint()
        text(R.string.hint_flat).assertIsDisplayed()
        tap(R.string.hint_choose_side)
        option(R.string.side_left).performClick()
        assertEquals(Orientation.LEFT, state.settings.orientation)
        text(R.string.hint_flat).assertDoesNotExist()

        engine.play { copy(position = Position.UP, angle = 0.0) }
        waitForHint()
        text(R.string.hint_other_position).assertIsDisplayed()
        compose.onNode(hasText(app.getString(R.string.position_auto)) and !isSelectable()).performClick()
        assertEquals(Orientation.AUTO, state.settings.orientation)
    }

    @Test
    fun aLeaningPhoneOffersToKeepThePictureLevel() {
        show(DemoStates.live.copy(angle = 12.0))
        waitForHint()
        text(R.string.hint_crooked).assertIsDisplayed()
        compose.onNode(hasText(app.getString(R.string.position_level)) and !isSelectable()).performClick()
        assertEquals(Orientation.LEVEL, state.settings.orientation)
        text(R.string.hint_crooked).assertDoesNotExist()
    }

    @Test
    @Config(qualifiers = "w320dp-h569dp")
    fun aSmallScreenShowsTheHintAsWell() {
        show(DemoStates.live)
        engine.play { copy(position = Position.FLAT, angle = null) }
        waitForHint()
        text(R.string.hint_flat).assertIsDisplayed()
    }

    @Test
    fun everyPageStartsAtItsTop() {
        show(DemoStates.live)
        text(R.string.framing_blur).performScrollTo()
        tap(R.string.page_camera)
        text(R.string.camera_back).assertIsDisplayed()
    }

    @Test
    fun showsOnlyWhatTheCameraCanDo() {
        show(DemoStates.live)
        tap(R.string.page_camera)
        for (text in listOf(R.string.zoom, R.string.brightness, R.string.light, R.string.frame_rate)) {
            text(text).assertExists()
        }
        tap(R.string.camera_front)
        assertEquals(DemoStates.frontCamera.id, state.settings.camera)
        for (text in listOf(R.string.zoom, R.string.brightness, R.string.light, R.string.frame_rate, R.string.resolution)) {
            text(text).assertDoesNotExist()
        }
        tap(R.string.mirror)
        assertTrue(state.settings.mirror)
    }

    @Test
    fun wifiNeedsThePermissionForTheNetwork() {
        show(DemoStates.ready)
        permissions.allow = false
        tap(R.string.wifi_allow)
        tap(R.string.wifi_reason_continue)
        assertEquals(listOf(Manifest.permission.ACCESS_LOCAL_NETWORK), permissions.asked)
        assertFalse(state.wifiAllowed)
        tap(R.string.cancel)

        permissions.allow = true
        tap(R.string.wifi_allow)
        tap(R.string.wifi_reason_continue)
        assertTrue(state.wifiAllowed)
        compose.onNodeWithText(DemoStates.ADDRESS, substring = true).assertExists()

        tap(R.string.wifi_allow)
        assertFalse(state.wifiAllowed)
    }

    @Test
    fun theMicrophoneIsOffUntilTheUserSwitchesItOn() {
        show(DemoStates.live.copy(soundWanted = true))
        assertEquals(emptyList<String>(), permissions.asked)
        microphone().assertIsOff()
        textWithPc(R.string.microphone_wanted).assertIsDisplayed()

        microphone().performClick().assertIsOn()
        assertEquals(listOf(Manifest.permission.RECORD_AUDIO), permissions.asked)
        assertTrue(state.microphoneAllowed)
        textWithPc(R.string.microphone_on).assertIsDisplayed()
        textWithPc(R.string.live_text_with_sound).assertIsDisplayed()

        microphone().performClick().assertIsOff()
        assertFalse(state.microphoneAllowed)
        textWithPc(R.string.live_text).assertIsDisplayed()
        microphone().performClick().assertIsOn()
        assertEquals("once is enough", 1, permissions.asked.size)
    }

    @Test
    fun whoDeniesTheMicrophoneIsShownTheWay() {
        permissions.allow = false
        show(DemoStates.live)
        microphone().performClick().assertIsOff()
        assertFalse(state.microphoneAllowed)
        text(R.string.blocked_microphone).assertIsDisplayed()
        tap(R.string.open_settings)
        assertEquals(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, shadowOf(app).nextStartedActivity.action)
    }

    @Test
    fun withoutItsPermissionTheMicrophoneCountsAsOff() {
        show(DemoStates.live.copy(microphoneAllowed = true, microphone = MicrophoneState.READY))
        microphone().assertIsOff().performClick().assertIsOn()
        assertEquals(listOf(Manifest.permission.RECORD_AUDIO), permissions.asked)
    }

    @Test
    fun theDarkScreenShowsThatTheMicrophoneIsOn() {
        show(DemoStates.sound.copy(streaming = false, problem = StreamProblem.CAMERA_IN_USE))
        option(R.string.dim_screen).performClick()
        option(R.string.microphone_is_on).assertIsDisplayed()
    }

    @Test
    fun onlyThePcOnTheScreenIsAllowed() {
        show(DemoStates.pairing)
        val stranger = PairingRequest(DemoStates.PC, "917350", Link.WIFI)
        compose.mainClock.autoAdvance = false
        compose.mainClock.advanceTimeBy(PAIRING_DELAY_MILLIS + 100)
        engine.play { copy(pairing = stranger) }
        compose.mainClock.advanceTimeByFrame()
        compose.mainClock.advanceTimeByFrame()
        compose.onNodeWithText("917 350").assertIsDisplayed()
        inDialog(R.string.allow).assertIsNotEnabled().performTouchInput { click() }
        assertEquals(stranger, state.pairing)
        assertNull(state.pc)

        compose.mainClock.autoAdvance = true
        compose.mainClock.advanceTimeBy(PAIRING_DELAY_MILLIS)
        inDialog(R.string.allow).performClick()
        assertEquals(stranger.pcName, state.pc?.name)
        assertNull(state.pairing)
    }

    @Test
    fun forgetsAPcOnlyAfterAsking() {
        show(DemoStates.ready)
        val remove = compose.onNodeWithContentDescription(app.getString(R.string.paired_remove_named, DemoStates.PC))
        remove.performScrollTo().performClick()
        tap(R.string.cancel)
        assertEquals(2, state.pairedPcs.size)
        remove.performClick()
        inDialog(R.string.paired_remove).performClick()
        assertEquals(listOf("Laptop in the living room"), state.pairedPcs.map { it.name })
        compose.onAllNodesWithText(DemoStates.PC).assertCountEquals(0)
    }

    @Test
    fun theScreenGetsDarkWhenNobodyTouchesIt() {
        show(DemoStates.live)
        compose.mainClock.advanceTimeBy(DIM_AFTER_MILLIS - 5000)
        text(R.string.dimmed_hint).assertDoesNotExist()
        compose.mainClock.advanceTimeBy(6000)
        text(R.string.dimmed_hint).assertIsDisplayed()
        text(R.string.live_title).assertIsDisplayed()
        text(R.string.switch_off).assertDoesNotExist()

        compose.onRoot().performTouchInput { click() }
        text(R.string.switch_off).assertIsDisplayed()
    }

    @Test
    fun theScreenStaysReadableForTalkBack() {
        val accessibility = app.getSystemService(Context.ACCESSIBILITY_SERVICE) as AccessibilityManager
        shadowOf(accessibility).setTouchExplorationEnabled(true)
        show(DemoStates.live)
        compose.mainClock.advanceTimeBy(2 * DIM_AFTER_MILLIS)
        text(R.string.switch_off).assertIsDisplayed()
    }

    @Test
    fun theScreenStaysOnNextToAnotherApp() {
        shadowOf(compose.activity).setInMultiWindowMode(true)
        show(DemoStates.live)
        compose.mainClock.advanceTimeBy(2 * DIM_AFTER_MILLIS)
        text(R.string.switch_off).assertIsDisplayed()

        option(R.string.dim_screen).performClick()
        text(R.string.dimmed_hint).assertIsDisplayed()
        val brightness = compose.activity.window.attributes.screenBrightness
        assertEquals(WindowManager.LayoutParams.BRIGHTNESS_OVERRIDE_NONE, brightness)
    }

    /** A hint appears only when there has been a reason for a moment. */
    private fun waitForHint() {
        compose.waitForIdle()
        compose.mainClock.advanceTimeBy(HINT_DELAY_MILLIS + 100)
    }

    private fun text(@StringRes id: Int) = compose.onNodeWithText(app.getString(id))

    private fun textWithPc(@StringRes id: Int) = compose.onNodeWithText(app.getString(id, DemoStates.PC), substring = true)

    private fun microphone() = compose.onNode(hasText(app.getString(R.string.microphone)) and isToggleable())

    private fun inDialog(@StringRes text: Int) =
        compose.onNode(hasText(app.getString(text)) and hasAnyAncestor(isDialog()))

    private fun option(@StringRes description: Int) = compose.onNodeWithContentDescription(app.getString(description))

    private fun tap(@StringRes text: Int) {
        compose.onNode(hasText(app.getString(text)) and hasClickAction()).performClick()
    }
}

/** Answers for the user when the app asks for a permission. */
private class AnsweredPermissions(private val app: Application) : ActivityResultRegistryOwner {
    var allow = true
    val asked = mutableListOf<String>()

    override val activityResultRegistry = object : ActivityResultRegistry() {
        override fun <I, O> onLaunch(
            requestCode: Int,
            contract: ActivityResultContract<I, O>,
            input: I,
            options: ActivityOptionsCompat?,
        ) {
            asked += input as String
            if (allow) shadowOf(app).grantPermissions(input)
            @Suppress("UNCHECKED_CAST")
            dispatchResult(requestCode, allow as O)
        }
    }
}
