plugins {
    alias(libs.plugins.android.library)
    alias(libs.plugins.jetbrains.kotlin.android)
}

android {
    namespace = "com.mparticle.mparticleroktbinding"
    compileSdk = 35

    defaultConfig {
        minSdk = 21

        testInstrumentationRunner = "androidx.test.runner.AndroidJUnitRunner"
    }

    buildTypes {
        release {
            isMinifyEnabled = false
            proguardFiles(
                getDefaultProguardFile("proguard-android-optimize.txt"),
                "proguard-rules.pro",
            )
        }
    }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_1_8
        targetCompatibility = JavaVersion.VERSION_1_8
    }
    kotlinOptions {
        jvmTarget = "1.8"
    }
}

configurations {
    create("copyDependencies") {
        isCanBeConsumed = false
        isCanBeResolved = true
        // Rokt SDK 6 pulls in Kotlin-Multiplatform artifacts (coil3, skiko). Pin the
        // Android/release variant so the AAR set resolves without variant ambiguity.
        attributes {
            attribute(
                com.android.build.api.attributes.BuildTypeAttr.ATTRIBUTE,
                objects.named(com.android.build.api.attributes.BuildTypeAttr::class.java, "release"),
            )
            attribute(
                org.jetbrains.kotlin.gradle.plugin.KotlinPlatformType.attribute,
                org.jetbrains.kotlin.gradle.plugin.KotlinPlatformType.androidJvm,
            )
        }
    }
}

dependencies {
    implementation(libs.mparticle.kit.rokt)
    implementation(libs.coroutines)
    implementation(libs.kotlin.stdlib)
    implementation(libs.androidx.lifecycle.common.jvm)
    implementation(libs.androidx.lifecycle.runtime.android)
    testImplementation(libs.junit)
    "copyDependencies"(libs.mparticle.kit.rokt)
}

project.afterEvaluate {
    tasks.register<Copy>("copyDeps") {
        rootSpec.eachFile {
            if (this.name.contains(".aar")) {
                // Rename mparticle AAR to the expected name
                if (this.name.contains("android-rokt-kit")) {
                    this.name = "com.mparticle-android-rokt-kit-6.3.0.aar"
                } else {
                    val groupName = this.file.parentFile.parentFile.parentFile.parentFile.name
                    this.name = groupName + "-" + this.name
                }
            }
        }
        from(configurations["copyDependencies"])
        into(layout.projectDirectory.dir("build/outputs/deps"))

        // Set duplicate handling strategy
        duplicatesStrategy = DuplicatesStrategy.FAIL
    }
    tasks.named("preBuild") { finalizedBy("copyDeps") }
}

// Run JVM unit tests when building AARs so both Buildkite and GitHub Actions execute them
// through dotnet build/pack without duplicating Gradle commands across CI scripts.
tasks.matching { it.name == "bundleDebugAar" }.configureEach {
    dependsOn("testDebugUnitTest")
}
tasks.matching { it.name == "bundleReleaseAar" }.configureEach {
    dependsOn("testReleaseUnitTest")
}
