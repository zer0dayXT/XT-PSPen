# PSPen

A C# S Pen mapper for the Android PS Remote Play app. The development target is a Samsung SM-X930 in landscape.

Build with .NET 11, the Android workload, SDK 37 and JDK 21. Run `dotnet build PSPen.Android` and install the signed ARM64 APK from the Debug output directory with `adb -s <serial> install -r <apk>`. Use a physical tablet.
