# JsonnetSharp

[![NuGet](https://img.shields.io/nuget/v/JsonnetSharp)](https://www.nuget.org/packages/JsonnetSharp)
[![NuGet Downloads](https://img.shields.io/nuget/dt/JsonnetSharp)](https://www.nuget.org/packages/JsonnetSharp)
[![Build](https://github.com/HanJaeJoon/JsonnetSharp/actions/workflows/nuget-publish.yml/badge.svg)](https://github.com/HanJaeJoon/JsonnetSharp/actions/workflows/nuget-publish.yml)
[![License: Apache-2.0](https://img.shields.io/badge/License-Apache%202.0-blue.svg)](LICENSE)

JsonnetSharp is a pure C# implementation of the [Jsonnet](https://jsonnet.org) data templating language.
It is a port of [google/go-jsonnet](https://github.com/google/go-jsonnet) v0.22.0: the lexer, parser, desugarer,
static analysis, interpreter and builtins follow go-jsonnet file by file, the standard library is the
`std.jsonnet` go-jsonnet embeds, and `std.parseYaml` uses a port of the YAML parser go-jsonnet uses
(goyaml.v2 from sigs.k8s.io/yaml). Output and error messages are the same text go-jsonnet produces.
It has no runtime dependencies.

Targets `netstandard2.0`, `netstandard2.1`, `net8.0`, and `net10.0`.

What JsonnetSharp provides:

- Evaluation of snippets and files, with external variables and top-level arguments
- File and in-memory importers, or your own `IJsonnetImporter`
- Native functions written in C#
- Multi-file (`-m`) and stream (`-y`) output
- The same output and error messages as go-jsonnet

## Installation

``` bash
dotnet add package JsonnetSharp
```

## Usage

### Snippets and files

``` c#
using JsonnetSharp;

var vm = new JsonnetVm();
string json = vm.EvaluateAnonymousSnippet("example.jsonnet", "{ name: 'app', replicas: 1 + 2 }");
// {
//    "name": "app",
//    "replicas": 3
// }

string fromFile = vm.EvaluateFile("config/main.jsonnet"); // imports resolve relative to the file
```

The file name given to `EvaluateAnonymousSnippet` is used in error messages; imports in the snippet resolve
relative to the current directory and the importer's library paths. The result is the JSON text, with a trailing
newline unless `OutputNewline` is `false`. With `StringOutput = true` the program must evaluate to a string, which
is returned as is (go-jsonnet's `-S`).

## Documentation

| Document | Contents |
|---|---|
| [Usage guide](https://github.com/HanJaeJoon/JsonnetSharp/blob/main/docs/usage.md) | External variables, importers, native functions, multiple files and streams, errors, threads and stack depth |
| [CHANGELOG](https://github.com/HanJaeJoon/JsonnetSharp/blob/main/CHANGELOG.md) | Changes in each version |

## Differences from go-jsonnet

- Source nested deeper than the evaluation stack allows fails with the static error "Exceeded maximum parse depth
  limit.". go-jsonnet has no such error; it crashes at about 100,000 levels.
- Strings are .NET strings, so a string longer than about 2^30 UTF-16 code units (or, for `std.parseYaml` and
  `std.encodeUTF8`, one whose UTF-8 form exceeds 2 GB) fails with "string is too long for .NET". go-jsonnet allows
  larger strings.
- go-jsonnet's output is nondeterministic in a few cases (which of several colliding YAML keys wins, which bad key
  an error names); JsonnetSharp always gives one of go-jsonnet's answers.
- `FileImporter` reports a directory import as "is a directory" and a path with reserved characters as not found
  on every OS, as go-jsonnet does on Linux.
- `FindDependencies` returns cleaned absolute paths but does not resolve symbolic links or the letter case stored
  on disk, which go-jsonnet does: a file imported under two spellings is listed twice.
- Not ported: `ExtNode`/`TlaNode` (AST-valued variables), the deprecated `EvaluateSnippet`, the command line
  programs (`jsonnet`, `jsonnetfmt`, `jsonnet-lint`), the formatter, the linter and the debugger.

## Tests

The tests run go-jsonnet's test suites through the library: the `testdata` golden files, the cpp-jsonnet test
suite and command tests, and the unit tests of the lexer, parser, builtins, VM and YAML parser.
[docs/dogfooding](docs/dogfooding) records the differential runs against go-jsonnet 0.22.0 done before release.

## License

Apache-2.0, like go-jsonnet. JsonnetSharp is derived from go-jsonnet, Copyright 2015-2017 Google Inc.; see
[LICENSE](LICENSE). The standard library `std.jsonnet` comes from [google/jsonnet](https://github.com/google/jsonnet)
(Apache-2.0). The YAML parser is ported from sigs.k8s.io/yaml (MIT and BSD) and its goyaml.v2 (Apache-2.0,
Copyright Canonical Ltd.), which is in part a port of libyaml (MIT, Copyright Kirill Simonov). Parts of the Go
standard library and golang.org/x/crypto are ported too (BSD). Their notices are in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md), which the NuGet package includes.
