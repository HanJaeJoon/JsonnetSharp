namespace JsonnetSharp.Tests;

// Regression tests for the 0.1.1 maintenance pass, and go-jsonnet binding tests
// (c-bindings-tests/compat_test.py, python/_jsonnet_test.py) that had no counterpart here.
public class MaintenanceTests
{
    private static string TempFile(string contents, string extension = ".jsonnet")
    {
        string path = Path.Combine(Path.GetTempPath(), "jsonnetsharp-" + Guid.NewGuid().ToString("N") + extension);
        File.WriteAllText(path, contents);
        return path;
    }

    // go: "open <path>/: The directory name is invalid."; .NET's text is localized and names the path twice.
    [Fact]
    public void FilePathWithTrailingSeparatorReportsGoText()
    {
        if (Path.DirectorySeparatorChar != '\\')
        {
            return;
        }
        string path = TempFile("1").Replace('\\', '/') + "/";
        System.Globalization.CultureInfo ui = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("ko-KR");
            Assert.StartsWith("RUNTIME ERROR: open " + path + ": The directory name is invalid.\n",
                Assert.Throws<JsonnetRuntimeException>(() => new JsonnetVm().EvaluateAnonymousSnippet("x", "import '" + path + "'")).Message);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = ui;
            File.Delete(path.TrimEnd('/'));
        }
    }

    // A cast to string[] let a caller put back a duplicate name after validation, which crashed evaluation.
    [Fact]
    public void NativeFunctionParametersCannotBeModified()
    {
        JsonnetNativeFunction f = new("f", new[] { "a", "b" }, args => args.Count);
        Assert.False(f.Parameters is string[]);
        Assert.Equal(new[] { "a", "b" }, f.Parameters);
    }

    // .NET 9 made float-to-integer casts saturating (NaN becomes 0); go on amd64 gives MinInt64 / MinInt32.
    [Fact]
    public void NanConvertsToIntegerLikeGo()
    {
        Assert.Equal("[-9223372036854776000,-9223372036854776000,-9223372036854776000,-4611686018427388000,\"\uFFFD\",\"\uFFFD\"]\n",
            new JsonnetVm { StringOutput = true }.EvaluateAnonymousSnippet("x",
                "local N = std.sum([std.sum([1e308, 1e308]), -std.sum([1e308, 1e308])]);\n" +
                "std.manifestJsonMinified([N | 0, 1 ^ N, -1 & N, N >> 1, std.char(N), '%c' % [N]])"));
    }

    [Fact]
    public void ImporterErrorOutsideEvaluationIsTheBareText()
    {
        JsonnetVm vm = new() { Importer = new MemoryImporter() };
        Assert.Equal("import not available nope.libsonnet",
            Assert.Throws<JsonnetException>(() => vm.ImportData("", "nope.libsonnet", out _)).Message);
    }

    [Fact]
    public void StringOutputAndOutputNewlineInMultiAndStreamModes()
    {
        JsonnetVm vm = new() { StringOutput = true, OutputNewline = false };
        IReadOnlyDictionary<string, string> files = vm.EvaluateAnonymousSnippetMulti("x", "{ a: 'text', b: 'more' }");
        Assert.Equal("text", files["a"]);
        Assert.Equal("more", files["b"]);
        Assert.StartsWith("RUNTIME ERROR: multi mode: top-level object's key b has a value of type float64, should be a string",
            Assert.Throws<JsonnetRuntimeException>(() => vm.EvaluateAnonymousSnippetMulti("x", "{ a: 'text', b: 1 }")).Message);
        Assert.Equal(new[] { "\"a\"\n", "1\n" }, vm.EvaluateAnonymousSnippetStream("x", "['a', 1]"));
    }

    // compat_test.py: test_jsonnet_evaluate_file_stream / _multi
    [Fact]
    public void EvaluateFileStreamAndMulti()
    {
        string stream = TempFile("[{ a: 1 }, 'two']");
        string multi = TempFile("{ 'b.json': [1], 'a.json': { x: true } }");
        try
        {
            JsonnetVm vm = new();
            Assert.Equal(new[] { "{\n   \"a\": 1\n}\n", "\"two\"\n" }, vm.EvaluateFileStream(stream));
            IReadOnlyDictionary<string, string> files = vm.EvaluateFileMulti(multi);
            Assert.Equal(new[] { "a.json", "b.json" }, files.Keys);
            Assert.Equal("{\n   \"x\": true\n}\n", files["a.json"]);
            Assert.Equal("[\n   1\n]\n", files["b.json"]);
        }
        finally
        {
            File.Delete(stream);
            File.Delete(multi);
        }
    }

    // compat_test.py: test_jsonnet_max_trace
    [Fact]
    public void MaxTraceCropsTheMiddleOfTheTrace()
    {
        JsonnetVm vm = new() { MaxTrace = 4 };
        string message = Assert.Throws<JsonnetRuntimeException>(() =>
            vm.EvaluateAnonymousSnippet("x", "local f(n) = if n == 0 then error 'e' else 1 + f(n - 1); f(10)")).Message;
        Assert.Equal(7, message.Split('\n').Length); // header, 2 frames, "...", 2 frames, ""
        Assert.Contains("\n\t...\n", message);
    }

    // compat_test.py: the "build" native callback; _jsonnet_test.py: return_types
    [Fact]
    public void NativeFunctionReturnsNestedValues()
    {
        JsonnetVm vm = new() { StringOutput = true };
        vm.NativeFunction(new JsonnetNativeFunction("build", new[] { "n" }, args => new Dictionary<string, object?>
        {
            ["int"] = 7,
            ["long"] = 8L,
            ["list"] = new List<object?> { null, true, "s", new Dictionary<string, object?> { ["d"] = (double)args[0]! + 0.5 } },
        }));
        Assert.Equal("{\"int\":7,\"list\":[null,true,\"s\",{\"d\":2.5}],\"long\":8}\n",
            vm.EvaluateAnonymousSnippet("x", "std.manifestJsonMinified(std.native('build')(2))"));
    }

    // _jsonnet_test.py: importbin of a file with a NUL byte, and an import without a trailing newline
    [Fact]
    public void ImportBinKeepsNulBytesAndImportNeedsNoFinalNewline()
    {
        JsonnetVm vm = new()
        {
            StringOutput = true,
            Importer = new MemoryImporter
            {
                Data =
                {
                    ["b.bin"] = JsonnetContents.FromBytes(new byte[] { 1, 2, 3, 0, 1, 2, 3 }),
                    ["n.libsonnet"] = JsonnetContents.FromString("{ v: 42 }"),
                },
            },
        };
        Assert.Equal("[1,2,3,0,1,2,3,42]\n",
            vm.EvaluateAnonymousSnippet("x", "std.manifestJsonMinified((importbin 'b.bin') + [(import 'n.libsonnet').v])"));
    }
}
