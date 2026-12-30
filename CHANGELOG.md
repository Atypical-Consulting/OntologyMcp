# Changelog

## [0.3.0](https://github.com/Atypical-Consulting/OntologyMcp/compare/v0.2.0...v0.3.0) (2026-12-30)


### Features

* publish to NuGet and the MCP Registry on release ([#12](https://github.com/Atypical-Consulting/OntologyMcp/issues/12)) ([1a00d01](https://github.com/Atypical-Consulting/OntologyMcp/commit/1a00d01606523666b91e0a743f64874dc3d9b78a))
* work for any owner, not only the author ([#11](https://github.com/Atypical-Consulting/OntologyMcp/issues/11)) ([9d952eb](https://github.com/Atypical-Consulting/OntologyMcp/commit/9d952eb9257b3ae758891c2ecd92b76da08543c7))

## [0.2.0](https://github.com/Atypical-Consulting/OntologyMcp/commits/v0.2.0) (2026-12-29)


### Features

* connect only Claude Code by default ([6661f4e](https://github.com/Atypical-Consulting/OntologyMcp/commit/6661f4ec6fcbcb7c8710556ca71cf7d66c636351))
* give sub-agents the rules, refuse forbidden commands, measure the search ([#5](https://github.com/Atypical-Consulting/OntologyMcp/issues/5)) ([eceb44c](https://github.com/Atypical-Consulting/OntologyMcp/commit/eceb44c689afbf97774911223fab6da2babb0468))
* keep only corrections and guardrails in memory, update the readme ([#4](https://github.com/Atypical-Consulting/OntologyMcp/issues/4)) ([69c9c56](https://github.com/Atypical-Consulting/OntologyMcp/commit/69c9c56b874f526e0d38f3c64cffd339de9375b2))
* load every rule at session start and keep the owner's words in notes ([#3](https://github.com/Atypical-Consulting/OntologyMcp/issues/3)) ([2c3bfea](https://github.com/Atypical-Consulting/OntologyMcp/commit/2c3bfea8efbdc7cee50b54e8f704ce1a77456ed1))
* load technical rules only in repositories, point to home and company rules ([9654229](https://github.com/Atypical-Consulting/OntologyMcp/commit/965422975248bf4c1082cd13867d19e2b63f938a))
* merge equivalent rules in an automatic daily dream ([#2](https://github.com/Atypical-Consulting/OntologyMcp/issues/2)) ([cbd1e2e](https://github.com/Atypical-Consulting/OntologyMcp/commit/cbd1e2e6d415393d2b10ae82294ec4e60f65c30d))
* personal context vault over MCP ([b4496be](https://github.com/Atypical-Consulting/OntologyMcp/commit/b4496be88241d9b9bfbbdbdef74935b799ac582c))
* search with the owner's own words ([#8](https://github.com/Atypical-Consulting/OntologyMcp/issues/8)) ([580991a](https://github.com/Atypical-Consulting/OntologyMcp/commit/580991a92ee90ccb21fd7664c133d0ce32166d38))
* separate scope for sub-agent fleets ([c01364a](https://github.com/Atypical-Consulting/OntologyMcp/commit/c01364a71aec368b3fa22948293ff55d620b7d3c))


### Bug Fixes

* count vault use only in conversations that received the context ([#7](https://github.com/Atypical-Consulting/OntologyMcp/issues/7)) ([7b60b37](https://github.com/Atypical-Consulting/OntologyMcp/commit/7b60b375ec0a9f093a1b5d9c9d66b4acc2f7980c))
* keep client folders outside repositories with the client, import side by side ([8519c70](https://github.com/Atypical-Consulting/OntologyMcp/commit/8519c707e3e48fc81c0b99266cd2681d700d9d4a))
* never truncate rules at session start, find projects on slow disks ([ec74a8e](https://github.com/Atypical-Consulting/OntologyMcp/commit/ec74a8ef3a83b50ea1ae1342eed7ca69d3d03f32))
* read conversations already open at the first capture, log what capture does ([6514746](https://github.com/Atypical-Consulting/OntologyMcp/commit/65147465178581002bc0edeb7fce57fbbc84654a))
