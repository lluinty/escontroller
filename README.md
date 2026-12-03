# escontroller

<p align="center">
  <img src="Assets/Images/escontroller-logo-hd.png" alt="escontroller logo" width="1100">
</p>

<p align="left">
  <a href="https://unity.com/"><img alt="Unity 6" src="https://img.shields.io/badge/Unity-6-black?logo=unity"></a>
  <a href="https://learn.microsoft.com/dotnet/csharp/"><img alt="C Sharp" src="https://img.shields.io/badge/Language-C%23-68217A?logo=csharp"></a>
  <a href="LICENSE"><img alt="MIT License" src="https://img.shields.io/badge/License-MIT-green.svg"></a>
  <img alt="Pre-alpha" src="https://img.shields.io/badge/Status-Pre--alpha-orange">
</p>

**escontroller** is a modular architecture library for Unity focused on building extensible, reusable character controllers.

The project separates shared controller infrastructure from reusable services and game-specific behavior. It is currently in **pre-alpha**: the public API and internal architecture are still evolving, and breaking changes should be expected.

## Project goals

- **Modularity** — compose controller behavior from independent modules.
- **Reusability** — keep shared functionality in the Core and CoreModules layers.
- **Extensibility** — allow project-specific modules without coupling them to the core.
- **Separation of concerns** — keep the Core independent from concrete gameplay systems.

## Architecture

The project is organized into three logical layers:

### Core

Provides foundational types, shared dependencies, and module lifecycle management.

Examples:
- `CoreController` — exposes shared dependencies and manages registered CoreModule instances.
- `ICoreModule` and `CoreModule` — module contract and base implementation.
- `ActionId` and `MovementActions` — typed action identifiers.

### CoreModules

Reusable services that extend the core and can be consumed by higher-level modules.

Examples:
- `CoreCheckGround` — checks contact with a surface using a physics sphere.
- `CoreActionsController` — registers actions and their authors.
- `CoreActionsPermissionsController` — manages action execution permissions and blockers.

`CoreController` manages only `CoreModule` instances. The `GameModules` layer is architecturally separate and is not part of the current implementation.

### GameModules

Intended for gameplay-specific systems built on top of Core and CoreModules. This layer is part of the architecture, but its module set is not yet implemented in the current project state.

## Documentation

- [Library API](Library%20API.md) — public API reference and current behavior.
- [Library API documentation guidelines](LIBRARY_API_DOCUMENTATION_GUIDELINES.md) — rules for maintaining accurate API documentation.
- [Architecture diagram](ARCHITECTURE.canvas) — editable architecture overview.

The API documentation describes implemented behavior, not planned features. When documentation and source code disagree, the source code is authoritative.

## Requirements and current limitations

- **Unity:** Unity 6 (project currently uses Unity 6000.6.7f1).
- **C#:** C# 8.0 or newer, as documented by the project.
- **Distribution:** this repository currently contains a Unity project, not a released Unity Package. It is not yet ready for installation through Unity Package Manager.
- **Compatibility:** pre-alpha APIs may change without backward-compatibility guarantees.

There is no stable release yet. Do not depend on this project for production-critical systems.

## Project status

**Current stage: Pre-alpha**

The repository is an early development snapshot. The following work remains before an initial alpha release:

- [x] Core infrastructure and CoreController.
- [x] CoreModule structure and lifecycle management.
- [ ] GameModule structure and lifecycle management. (Not implemented)
- [ ] Complete the initial set of CoreModules.
- [ ] Implement the initial set of GameModules.
- [ ] Provide ready-to-use controller implementations.
- [ ] Prepare and validate Unity Package distribution.
- [ ] Add automated tests and CI validation.

## Contributing

The project is not yet accepting external contributions. Bug reports, questions, and feature suggestions can be submitted through [GitHub Issues](https://github.com/lluinty/escontroller-dev/issues).

Before proposing changes to the public API, review the [documentation guidelines](LIBRARY_API_DOCUMENTATION_GUIDELINES.md). Any change to the public contract should be accompanied by an update to [Library API](Library%20API.md).

## License

This project is licensed under the [MIT License](LICENSE). You may use, modify, distribute, and use it commercially, provided that the copyright and license notice are included with copies or substantial portions of the software.

## Repository topics

`unity` · `unity3d` · `csharp` · `game-development` · `character-controller` · `modular-architecture` · `unity-library` · `pre-alpha`
