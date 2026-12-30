package com.mparticle.mparticleroktbinding

import com.rokt.roktsdk.FulfillmentAttributes
import com.rokt.roktsdk.RoktEvent
import org.junit.Assert.assertEquals
import org.junit.Test
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.DataInputStream
import java.io.DataOutputStream
import java.lang.reflect.Proxy

class MParticleRoktBindingTest {
    private val noOpFulfillment =
        object : FulfillmentAttributes {
            override fun sendAttributes(attributes: Map<String, String>) {}
        }

    @Test
    fun flattenMapsAllKnownEventsToFixedNames() {
        assertEquals(
            mapOf("event" to "ShowLoadingIndicator"),
            MParticleRoktBinding.flatten(RoktEvent.ShowLoadingIndicator),
        )
        assertEquals(
            mapOf("event" to "HideLoadingIndicator"),
            MParticleRoktBinding.flatten(RoktEvent.HideLoadingIndicator),
        )
        assertEquals(
            mapOf("event" to "OfferEngagement", "placementId" to "p1"),
            MParticleRoktBinding.flatten(RoktEvent.OfferEngagement("p1")),
        )
        assertEquals(
            mapOf("event" to "PositiveEngagement", "placementId" to "p1"),
            MParticleRoktBinding.flatten(RoktEvent.PositiveEngagement("p1")),
        )
        assertEquals(
            mapOf("event" to "FirstPositiveEngagement", "placementId" to "p1"),
            MParticleRoktBinding.flatten(RoktEvent.FirstPositiveEngagement("p1", noOpFulfillment)),
        )
        assertEquals(
            mapOf("event" to "PlacementInteractive", "placementId" to "p1"),
            MParticleRoktBinding.flatten(RoktEvent.PlacementInteractive("p1")),
        )
        assertEquals(
            mapOf("event" to "PlacementReady", "placementId" to "p1"),
            MParticleRoktBinding.flatten(RoktEvent.PlacementReady("p1")),
        )
        assertEquals(
            mapOf("event" to "PlacementClosed", "placementId" to "p1"),
            MParticleRoktBinding.flatten(RoktEvent.PlacementClosed("p1")),
        )
        assertEquals(
            mapOf("event" to "PlacementCompleted", "placementId" to "p1"),
            MParticleRoktBinding.flatten(RoktEvent.PlacementCompleted("p1")),
        )
        assertEquals(
            mapOf("event" to "PlacementFailure", "placementId" to "p1"),
            MParticleRoktBinding.flatten(RoktEvent.PlacementFailure("p1")),
        )
        assertEquals(
            mapOf("event" to "PlacementFailure"),
            MParticleRoktBinding.flatten(RoktEvent.PlacementFailure(null)),
        )
        assertEquals(
            mapOf("event" to "InitComplete", "status" to "true"),
            MParticleRoktBinding.flatten(RoktEvent.InitComplete(true)),
        )
        assertEquals(
            mapOf("event" to "InitComplete", "status" to "false"),
            MParticleRoktBinding.flatten(RoktEvent.InitComplete(false)),
        )
        assertEquals(
            mapOf(
                "event" to "OpenUrl",
                "placementId" to "p1",
                "url" to "https://example.com",
            ),
            MParticleRoktBinding.flatten(RoktEvent.OpenUrl("p1", "https://example.com")),
        )
        assertEquals(
            mapOf(
                "event" to "CartItemInstantPurchase",
                "placementId" to "p1",
                "cartItemId" to "cart-1",
                "catalogItemId" to "cat-1",
                "currency" to "USD",
                "description" to "Sample item",
                "linkedProductId" to "prod-1",
                "totalPrice" to "19.98",
                "quantity" to "2",
                "unitPrice" to "9.99",
            ),
            MParticleRoktBinding.flatten(
                RoktEvent.CartItemInstantPurchase(
                    identifier = "p1",
                    cartItemId = "cart-1",
                    catalogItemId = "cat-1",
                    currency = "USD",
                    description = "Sample item",
                    linkedProductId = "prod-1",
                    totalPrice = 19.98,
                    quantity = 2,
                    unitPrice = 9.99,
                ),
            ),
        )
    }

    @Test
    fun flattenMapsUnrecognizedEventToUnknown() {
        val unknownEvent =
            Proxy.newProxyInstance(
                RoktEvent::class.java.classLoader,
                arrayOf(RoktEvent::class.java),
            ) { proxy, method, args ->
                when (method.name) {
                    "equals" -> proxy === args?.firstOrNull()
                    "hashCode" -> System.identityHashCode(proxy)
                    "toString" -> "UnknownRoktEvent"
                    else -> null
                }
            } as RoktEvent

        assertEquals(
            mapOf("event" to "Unknown"),
            MParticleRoktBinding.flatten(unknownEvent),
        )
    }

    @Test
    fun flattenMapsObfuscatedEventClassesToFixedNames() {
        val bindingLoader =
            MParticleRoktBinding::class.java.classLoader
                ?: error("Missing binding class loader")
        val eventLoader =
            RoktEvent::class.java.classLoader
                ?: error("Missing RoktEvent class loader")
        val loader = ObfuscatingClassLoader(bindingLoader, eventLoader, SUBTYPE_RENAMES)
        val bindingClass = loader.loadClass(BINDING_CLASS_NAME)
        val bindingInstance = bindingClass.getField("INSTANCE").get(null)
        val flattenMethod =
            bindingClass.declaredMethods.single { method ->
                method.name.startsWith("flatten$") &&
                    method.parameterTypes.contentEquals(arrayOf(RoktEvent::class.java))
            }
        flattenMethod.isAccessible = true

        val cases =
            listOf(
                obfSingleton(loader, "obf.E01") to mapOf("event" to "ShowLoadingIndicator"),
                obfSingleton(loader, "obf.E02") to mapOf("event" to "HideLoadingIndicator"),
                obfEvent(loader, "obf.E03", arrayOf(String::class.java), "p1") to
                    mapOf("event" to "OfferEngagement", "placementId" to "p1"),
                obfEvent(loader, "obf.E04", arrayOf(String::class.java), "p1") to
                    mapOf("event" to "PositiveEngagement", "placementId" to "p1"),
                obfEvent(
                    loader,
                    "obf.E05",
                    arrayOf(String::class.java, FulfillmentAttributes::class.java),
                    "p1",
                    noOpFulfillment,
                ) to mapOf("event" to "FirstPositiveEngagement", "placementId" to "p1"),
                obfEvent(loader, "obf.E06", arrayOf(String::class.java), "p1") to
                    mapOf("event" to "PlacementInteractive", "placementId" to "p1"),
                obfEvent(loader, "obf.E07", arrayOf(String::class.java), "p1") to
                    mapOf("event" to "PlacementReady", "placementId" to "p1"),
                obfEvent(loader, "obf.E08", arrayOf(String::class.java), "p1") to
                    mapOf("event" to "PlacementClosed", "placementId" to "p1"),
                obfEvent(loader, "obf.E09", arrayOf(String::class.java), "p1") to
                    mapOf("event" to "PlacementCompleted", "placementId" to "p1"),
                obfEvent(loader, "obf.E10", arrayOf(String::class.java), "p1") to
                    mapOf("event" to "PlacementFailure", "placementId" to "p1"),
                obfEvent(loader, "obf.E10", arrayOf(String::class.java), null) to
                    mapOf("event" to "PlacementFailure"),
                obfEvent(loader, "obf.E11", arrayOf(Boolean::class.javaPrimitiveType!!), true) to
                    mapOf("event" to "InitComplete", "status" to "true"),
                obfEvent(loader, "obf.E11", arrayOf(Boolean::class.javaPrimitiveType!!), false) to
                    mapOf("event" to "InitComplete", "status" to "false"),
                obfEvent(
                    loader,
                    "obf.E12",
                    arrayOf(String::class.java, String::class.java),
                    "p1",
                    "https://example.com",
                ) to
                    mapOf(
                        "event" to "OpenUrl",
                        "placementId" to "p1",
                        "url" to "https://example.com",
                    ),
                obfEvent(
                    loader,
                    "obf.E13",
                    arrayOf(
                        String::class.java,
                        String::class.java,
                        String::class.java,
                        String::class.java,
                        String::class.java,
                        String::class.java,
                        Double::class.javaPrimitiveType!!,
                        Int::class.javaPrimitiveType!!,
                        Double::class.javaPrimitiveType!!,
                    ),
                    "p1",
                    "cart-1",
                    "cat-1",
                    "USD",
                    "Sample item",
                    "prod-1",
                    19.98,
                    2,
                    9.99,
                ) to
                    mapOf(
                        "event" to "CartItemInstantPurchase",
                        "placementId" to "p1",
                        "cartItemId" to "cart-1",
                        "catalogItemId" to "cat-1",
                        "currency" to "USD",
                        "description" to "Sample item",
                        "linkedProductId" to "prod-1",
                        "totalPrice" to "19.98",
                        "quantity" to "2",
                        "unitPrice" to "9.99",
                    ),
            )

        for ((event, expected) in cases) {
            val expectedSimpleName = event.javaClass.name.substringAfterLast('.')
            assertEquals(expectedSimpleName, event.javaClass.simpleName)
            assertEquals(expectedSimpleName, event::class.simpleName)
            assertEquals(expected, flattenMethod.invoke(bindingInstance, event))
        }
    }
}

private const val BINDING_CLASS_NAME = "com.mparticle.mparticleroktbinding.MParticleRoktBinding"

private val SUBTYPE_NAME_REGEX = Regex("com/rokt/roktsdk/RoktEvent\\$([A-Za-z0-9_]+)")

private val SUBTYPE_RENAMES =
    mapOf(
        "com/rokt/roktsdk/RoktEvent\$ShowLoadingIndicator" to "obf/E01",
        "com/rokt/roktsdk/RoktEvent\$HideLoadingIndicator" to "obf/E02",
        "com/rokt/roktsdk/RoktEvent\$OfferEngagement" to "obf/E03",
        "com/rokt/roktsdk/RoktEvent\$PositiveEngagement" to "obf/E04",
        "com/rokt/roktsdk/RoktEvent\$FirstPositiveEngagement" to "obf/E05",
        "com/rokt/roktsdk/RoktEvent\$PlacementInteractive" to "obf/E06",
        "com/rokt/roktsdk/RoktEvent\$PlacementReady" to "obf/E07",
        "com/rokt/roktsdk/RoktEvent\$PlacementClosed" to "obf/E08",
        "com/rokt/roktsdk/RoktEvent\$PlacementCompleted" to "obf/E09",
        "com/rokt/roktsdk/RoktEvent\$PlacementFailure" to "obf/E10",
        "com/rokt/roktsdk/RoktEvent\$InitComplete" to "obf/E11",
        "com/rokt/roktsdk/RoktEvent\$OpenUrl" to "obf/E12",
        "com/rokt/roktsdk/RoktEvent\$CartItemInstantPurchase" to "obf/E13",
    )

private fun obfSingleton(
    loader: ClassLoader,
    className: String,
): RoktEvent = loader.loadClass(className).getField("INSTANCE").get(null) as RoktEvent

private fun obfEvent(
    loader: ClassLoader,
    className: String,
    parameterTypes: Array<Class<*>>,
    vararg args: Any?,
): RoktEvent =
    loader
        .loadClass(className)
        .getConstructor(*parameterTypes)
        .newInstance(*args) as RoktEvent

/**
 * Loads MParticleRoktBinding and the 13 RoktEvent subtypes with renamed internal names so
 * any regression to reflective class-name lookup fails just as it would under R8/ProGuard.
 */
private class ObfuscatingClassLoader(
    private val bindingResourceLoader: ClassLoader,
    private val eventResourceLoader: ClassLoader,
    private val renames: Map<String, String>,
) : ClassLoader(bindingResourceLoader) {
    private val reverseRenames = renames.entries.associate { (old, new) -> new to old }

    override fun loadClass(
        name: String,
        resolve: Boolean,
    ): Class<*> {
        val cached = findLoadedClass(name)
        if (cached != null) {
            return cached
        }
        val internalName = name.replace('.', '/')
        val originalInternalName = reverseRenames[internalName]
        val bytes =
            when {
                originalInternalName != null -> {
                    val raw = readClassBytes(eventResourceLoader, originalInternalName)
                    rewriteClassBytes(raw, renames, stripNestAndInner = true)
                }
                name == BINDING_CLASS_NAME || name.startsWith("$BINDING_CLASS_NAME\$") -> {
                    val raw = readClassBytes(bindingResourceLoader, internalName)
                    rewriteClassBytes(raw, renames, stripNestAndInner = false)
                }
                else -> return super.loadClass(name, resolve)
            }
        val defined = defineClass(name, bytes, 0, bytes.size)
        if (resolve) {
            resolveClass(defined)
        }
        return defined
    }
}

private fun readClassBytes(
    loader: ClassLoader,
    internalName: String,
): ByteArray {
    val resource = "$internalName.class"
    val stream =
        loader.getResourceAsStream(resource)
            ?: error("Missing class resource: $resource")
    return stream.use { it.readBytes() }
}

private fun rewriteClassBytes(
    bytes: ByteArray,
    renames: Map<String, String>,
    stripNestAndInner: Boolean,
): ByteArray {
    val input = DataInputStream(ByteArrayInputStream(bytes))
    val outputBytes = ByteArrayOutputStream(bytes.size)
    val output = DataOutputStream(outputBytes)

    output.writeInt(input.readInt()) // magic
    output.writeShort(input.readUnsignedShort()) // minor
    output.writeShort(input.readUnsignedShort()) // major

    val cpCount = input.readUnsignedShort()
    output.writeShort(cpCount)
    val utf8Values = arrayOfNulls<String>(cpCount)
    var index = 1
    while (index < cpCount) {
        val tag = input.readUnsignedByte()
        output.writeByte(tag)
        when (tag) {
            1 -> {
                val original = input.readUTF()
                val updated =
                    SUBTYPE_NAME_REGEX.replace(original) { match ->
                        renames[match.value] ?: match.value
                    }
                utf8Values[index] = updated
                output.writeUTF(updated)
            }
            3, 4, 9, 10, 11, 12, 17, 18 -> copyBytes(input, output, 4)
            5, 6 -> {
                copyBytes(input, output, 8)
                // Long and Double occupy two constant pool entries per JVMS 4.4.5.
                index += 1
            }
            7, 8, 16, 19, 20 -> copyBytes(input, output, 2)
            15 -> copyBytes(input, output, 3)
            else -> error("Unsupported constant pool tag: $tag")
        }
        index += 1
    }

    if (!stripNestAndInner) {
        output.write(input.readBytes())
        output.flush()
        return outputBytes.toByteArray()
    }

    copyBytes(input, output, 6) // access_flags, this_class, super_class
    val interfacesCount = input.readUnsignedShort()
    output.writeShort(interfacesCount)
    copyBytes(input, output, interfacesCount * 2)

    repeat(2) {
        val memberCount = input.readUnsignedShort()
        output.writeShort(memberCount)
        repeat(memberCount) {
            copyBytes(input, output, 6)
            val attrCount = input.readUnsignedShort()
            output.writeShort(attrCount)
            repeat(attrCount) {
                output.writeShort(input.readUnsignedShort())
                val attrLength = input.readInt()
                output.writeInt(attrLength)
                copyBytes(input, output, attrLength)
            }
        }
    }

    // Drop InnerClasses/NestHost/NestMembers so renamed top-level classes do not leak
    // their original simple names or create cross-classloader nest mismatches.
    val classAttrCount = input.readUnsignedShort()
    val keptAttrs = ArrayList<Pair<Int, ByteArray>>(classAttrCount)
    repeat(classAttrCount) {
        val nameIndex = input.readUnsignedShort()
        val attrLength = input.readInt()
        val attrData = ByteArray(attrLength)
        input.readFully(attrData)
        val attrName = utf8Values[nameIndex]
        if (attrName != "InnerClasses" && attrName != "NestHost" && attrName != "NestMembers") {
            keptAttrs.add(nameIndex to attrData)
        }
    }
    output.writeShort(keptAttrs.size)
    for ((nameIndex, attrData) in keptAttrs) {
        output.writeShort(nameIndex)
        output.writeInt(attrData.size)
        output.write(attrData)
    }
    output.flush()
    return outputBytes.toByteArray()
}

private fun copyBytes(
    input: DataInputStream,
    output: DataOutputStream,
    count: Int,
) {
    val buffer = ByteArray(count)
    input.readFully(buffer)
    output.write(buffer)
}
