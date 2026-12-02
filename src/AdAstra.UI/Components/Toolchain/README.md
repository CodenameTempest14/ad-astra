# Toolchain components

`ToolchainTable` (template `shared-toolchain-status`): the card that lists the five programming languages with Ready / Missing, version, path, and the what / why / fix text for a missing one. It only draws a list it is given; the page `Pages/Toolchains.razor` asks `IToolchainService` for it.
