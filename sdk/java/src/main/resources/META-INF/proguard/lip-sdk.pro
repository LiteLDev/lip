# Consumer rules of lip-sdk, which R8 and ProGuard apply to an app that depends on it.
#
# Gson maps JSON documents to these classes by the names of their fields, through reflection: their fields and their
# no-argument constructors must keep their names. Generic signatures tell Gson the element types of their lists and
# maps.
-keepattributes Signature,InnerClasses,EnclosingMethod

# The catalogue wire DTOs (catalog.v5.json cache, index.json, and <id>/index.json mod detail documents).
-keep class org.levimc.lip.internal.catalog.CatalogWire$* { <fields>; <init>(); }

# Hook commands are killed with their descendants through java.lang.ProcessHandle only where the runtime has it, as a
# JVM does and Android does not; the annotation that marks that code for Animal Sniffer is not in the JAR.
-dontwarn java.lang.ProcessHandle
-dontwarn org.codehaus.mojo.animal_sniffer.IgnoreJRERequirement
