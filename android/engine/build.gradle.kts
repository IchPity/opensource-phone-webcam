// Camera, encoder, server and foreground service.
plugins {
    alias(libs.plugins.android.library)
    alias(libs.plugins.kotlin.serialization)
}

android {
    namespace = "io.github.ichpity.phonewebcam.engine"
    compileSdk = 37

    defaultConfig {
        minSdk = 26
        testInstrumentationRunner = "androidx.test.runner.AndroidJUnitRunner"
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    testOptions {
        // For android.util.Log in JVM tests.
        unitTests.isReturnDefaultValues = true
    }
}

dependencies {
    api(project(":protocol"))
    api(libs.kotlinx.coroutines.android)
    implementation(libs.androidx.core.ktx)

    testImplementation(testFixtures(project(":protocol")))
    testImplementation(libs.junit)
    androidTestImplementation(testFixtures(project(":protocol")))
    androidTestImplementation(libs.androidx.test.ext.junit)
    androidTestImplementation(libs.androidx.test.runner)
}
