# Native analysis chart migration checks

Run `run_linux.py --dotnet <path> --csc <path> --runtime-dir <path>` to check
XAML chart instances, native API names and autorange wiring in migrated product
windows. It also compiles the actual native tick formatter and Y-margin/fit
methods with isolated state. This is a static/extracted-code check, not a
.NET 10/WPF build, visual parity test, real device run, or complete SciChart
removal. Some unrelated chart types and app windows still use SciChart.
