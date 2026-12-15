# Consumer rules of lip-sdk, which R8 and ProGuard apply to an app that depends on it.
#
# Gson maps JSON documents to these classes by the names of their fields, through reflection: their fields and their
# no-argument constructors must keep their names. Generic signatures tell Gson the element types of their lists and
# maps.
-keepattributes Signature,InnerClasses,EnclosingMethod

# The catalogue copy on disk (catalog.v5.json) and the catalogue index (index.json).
-keep class org.levimc.lip.catalog.Catalog$Cache$Doc { <fields>; <init>(); }
-keep class org.levimc.lip.catalog.Catalog$Client$IndexDoc { <fields>; <init>(); }
-keep class org.levimc.lip.catalog.Catalog$Client$IndexDoc$Mod { <fields>; <init>(); }

# The file of a mod in the catalogue, with its nested types; the file of LeviLamina gives the loader list.
-keep class org.levimc.lip.catalog.CatalogModels$Detail { <fields>; <init>(); }
-keep class org.levimc.lip.catalog.CatalogModels$Detail$* { <fields>; <init>(); }

# Hook commands are killed with their descendants through java.lang.ProcessHandle only where the runtime has it, as a
# JVM does and Android does not; the annotation that marks that code for Animal Sniffer is not in the JAR.
-dontwarn java.lang.ProcessHandle
-dontwarn org.codehaus.mojo.animal_sniffer.IgnoreJRERequirement
