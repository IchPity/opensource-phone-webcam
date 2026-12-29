// Messages, framing, pairing and picture geometry. Plain Kotlin, so that it runs in fast JVM tests.
plugins {
    alias(libs.plugins.kotlin.jvm)
    alias(libs.plugins.kotlin.serialization)
    // The PC side of the protocol, for the tests of all modules.
    `java-test-fixtures`
}

kotlin {
    jvmToolchain(25)
    compilerOptions {
        jvmTarget = org.jetbrains.kotlin.gradle.dsl.JvmTarget.JVM_17
    }
}

java {
    sourceCompatibility = JavaVersion.VERSION_17
    targetCompatibility = JavaVersion.VERSION_17
}

sourceSets.test {
    resources.srcDir(rootDir.resolve("../protocol/test-vectors"))
}

dependencies {
    api(libs.kotlinx.serialization.json)
    testImplementation(libs.junit)
}
