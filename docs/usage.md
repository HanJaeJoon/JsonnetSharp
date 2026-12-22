# Usage guide

[README](../README.md)

The [README](../README.md) shows how to evaluate snippets and files. This guide covers the rest of the API.

## External variables and top-level arguments

``` c#
var vm = new JsonnetVm();
vm.ExtVar("env", "prod");                       // std.extVar('env') == "prod"
vm.ExtCode("limits", "{ cpu: 2, mem: '1Gi' }"); // evaluated as Jsonnet code
vm.TlaVar("name", "api");                       // arguments of a top-level function
vm.TlaCode("replicas", "3");

string json = vm.EvaluateAnonymousSnippet("main.jsonnet", @"
function(name, replicas) {
  name: name,
  env: std.extVar('env'),
  replicas: replicas,
  cpu: std.extVar('limits').cpu,
}");
```

`ExtReset` and `TlaReset` clear them. `MaxStack` (default 500) and `MaxTrace` (default 20, 0 for no limit) are
go-jsonnet's `-s` and `-t`; `SetTraceOut` redirects `std.trace` output (standard error by default).

## Importers

`vm.Importer` is a `FileImporter` by default. Add library directories with `JPaths` (go-jsonnet's `-J`; later
entries win):

``` c#
var vm = new JsonnetVm { Importer = new FileImporter { JPaths = { "vendor", "lib" } } };
```

`MemoryImporter` serves imports from a dictionary, which is handy for tests or code kept in a database:

``` c#
var vm = new JsonnetVm
{
    Importer = new MemoryImporter
    {
        Data =
        {
            ["lib.libsonnet"] = JsonnetContents.FromString("{ greet(n): 'hello ' + n }"),
            ["logo.png"] = JsonnetContents.FromBytes(File.ReadAllBytes("logo.png")), // for importbin
        },
    },
};
vm.EvaluateAnonymousSnippet("main.jsonnet", "(import 'lib.libsonnet').greet('world')"); // "hello world"
```

Custom importers implement `IJsonnetImporter`. They report a missing file by throwing, and must return the same
`JsonnetContents` instance each time for the same location, because the VM caches imports. Assigning `vm.Importer`
clears that cache; otherwise the same VM does not re-read a file changed on disk, as in go-jsonnet. A `FileImporter`
also caches the files it has read for its own lifetime, so assign a new `FileImporter` to see a changed file. A
`FileImporter` may be shared by VMs on different threads; a shared custom importer must be thread-safe.

`ResolveImport`, `ImportData` and `FindDependencies` expose the importer as go-jsonnet's VM does. `ImportData`
returns the `JsonnetContents`, whose `Data` keeps the raw bytes. Their importer errors are the importer's text alone,
without a stack trace or trailing newline.

## Native functions

``` c#
var vm = new JsonnetVm();
vm.NativeFunction(new JsonnetNativeFunction("sha256", new[] { "s" }, args =>
{
    using var sha = System.Security.Cryptography.SHA256.Create();
    byte[] hash = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes((string)args[0]!));
    return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
}));
vm.EvaluateAnonymousSnippet("x.jsonnet", "std.native('sha256')('abc')");
```

Arguments arrive as JSON values: `null`, `bool`, `double`, `string`, `List<object?>` and
`Dictionary<string, object?>`. The result may be one of those, an `int`, `long`, `short` or `sbyte`, or any
`IList<object?>` or `IDictionary<string, object?>`. An exception the function throws becomes a Jsonnet runtime
error with the exception as `InnerException` (an `OutOfMemoryException` is not caught); so does one thrown while the
result is read.

## Multiple files and streams

``` c#
IReadOnlyDictionary<string, string> files = vm.EvaluateAnonymousSnippetMulti("m.jsonnet",
    "{ 'a.json': { x: 1 }, 'b.json': [1, 2] }");      // go-jsonnet's -m: one JSON text per field
IReadOnlyList<string> docs = vm.EvaluateAnonymousSnippetStream("s.jsonnet",
    "[{ kind: 'Service' }, { kind: 'Deployment' }]"); // go-jsonnet's -y: one JSON text per element
```

`EvaluateFileMulti` and `EvaluateFileStream` do the same for files. With `StringOutput = true` the multi methods
require every field to be a string and return it as is; the stream methods ignore `StringOutput` and
`OutputNewline`, as go-jsonnet does.

## Errors

``` c#
try
{
    vm.EvaluateAnonymousSnippet("bad.jsonnet", "{ a: 1 }.b");
}
catch (JsonnetException e)
{
    Console.Error.WriteLine(e.Message);
    // RUNTIME ERROR: Field does not exist: b
    //     bad.jsonnet:1:1-11    $
    //     During evaluation
}
```

`JsonnetStaticException` is thrown for syntax and static errors, `JsonnetRuntimeException` for errors during
evaluation; both derive from `JsonnetException`, whose message is the text go-jsonnet prints (stack trace lines
are tab-separated). "INTERNAL ERROR" messages link this project's issue tracker instead of go-jsonnet's. A `null`
argument throws `ArgumentNullException`.

## Threads and stack depth

go-jsonnet grows its stack up to 1 GB, so each evaluation runs on a thread with a big stack while the caller
waits: 256 MB by default, 32 MB on .NET Framework (which commits a thread's whole stack, so each concurrent
evaluation costs that much commit charge) and 16 MB in a 32-bit process. The depth a program can reach then does
not depend on the caller's thread. Evaluation threads are pooled for the process and reused for back-to-back
evaluations; a VM is not tied to one of them, so two evaluations of the same VM may run on different threads. In a
32-bit process, evaluations beyond 512 MB of evaluation thread stacks run on the calling thread instead. A nonzero
`EvaluationStackSize` must be at least `JsonnetVm.MinEvaluationStackSize` (1 MB).

Importers, native functions and the `std.trace` writer are called on that thread. One that needs the caller's
thread (a lock the caller holds, a UI thread, thread-static state) deadlocks or misses it; set
`vm.EvaluationStackSize = 0` to evaluate on the calling thread instead, which limits the depth to what that
thread's stack allows (it should be at least 1 MB). Culture and `AsyncLocal` values flow to the evaluation thread.

There is no cancellation token. If the waiting thread is interrupted (or aborted on .NET Framework), the evaluation
stops at its next function call (or inside `std.range` and `std.makeArray`) before the exception propagates; other
builtins finish their current call first. With `EvaluationStackSize = 0` there is no waiting thread, so an interrupt
does not stop the evaluation.

A `JsonnetVm` is not thread-safe; use one per thread (creating one is cheap).
