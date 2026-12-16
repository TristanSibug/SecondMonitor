plugins {
    alias(libs.plugins.android.application)
}

android {
    namespace = "com.example.secondmonitor"
    compileSdk {
        version = release(37)
    }

    defaultConfig {
        applicationId = "com.example.secondmonitor"
        minSdk = 21
        targetSdk = 37
        versionCode = 3
        versionName = "1.2"

        testInstrumentationRunner = "androidx.test.runner.AndroidJUnitRunner"
    }

    buildTypes {
        release {
            isDebuggable = false
            // v1.1 was distributed with the original Android Studio key. Reuse
            // that key for updates without inheriting the debug build type.
            if (providers.gradleProperty("signTabletUpdate").orNull == "true") {
                val original = signingConfigs.getByName("debug")
                check(original.storeFile?.isFile == true) {
                    "Original Android keystore missing. Restore the v1.1 debug.keystore backup before building Setup."
                }
                signingConfig = original
            }
            optimization {
                enable = true
                packageScope = setOf("androidx.**", "kotlin.**", "kotlinx.**")
            }
        }
    }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_11
        targetCompatibility = JavaVersion.VERSION_11
    }
}

androidComponents {
    onVariants { variant ->
        val suffix = if (variant.buildType == "release") "" else "-${variant.name}"
        variant.outputs.single().let { output ->
            output.outputFileName.set(output.versionName.map { version ->
                "SecondMonitor-$version$suffix.apk"
            })
        }
    }
}

/*dependencies {
    implementation(libs.activity.ktx)
    implementation(libs.appcompat)
    implementation(libs.constraintlayout)
    implementation(libs.material)
    testImplementation(libs.junit)
    androidTestImplementation(libs.espresso.core)
    androidTestImplementation(libs.ext.junit)
} */
