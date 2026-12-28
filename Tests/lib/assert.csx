// parents: @.frostline/graph/s-testing.xml
using System.Runtime.CompilerServices;
using System.IO;

static class Assert
{
    static void Fail(string expected, object actual, string message, string expr, string file, int line)
    {
        throw new Exception($"{Path.GetFileName(file)}:{line} {message}\nExpression: {expr}\nExpected: {expected}\nActual: {actual ?? "null"}");
    }

    public static void True(bool value, string message = null,
        [CallerArgumentExpression("value")] string expr = "", [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        if (!value) Fail("true", value, message, expr, file, line);
    }

    public static void False(bool value, string message = null,
        [CallerArgumentExpression("value")] string expr = "", [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        if (value) Fail("false", value, message, expr, file, line);
    }

    public static void Equal<T>(T expected, T actual, string message = null,
        [CallerArgumentExpression("actual")] string expr = "", [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) Fail(expected?.ToString() ?? "null", actual, message, expr, file, line);
    }

    public static void Null(object value, string message = null,
        [CallerArgumentExpression("value")] string expr = "", [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        if (value != null) Fail("null", value, message, expr, file, line);
    }

    public static void NotNull(object value, string message = null,
        [CallerArgumentExpression("value")] string expr = "", [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        if (value == null) Fail("non-null", value, message, expr, file, line);
    }

    public static void Empty<T>(IEnumerable<T> items, string message = null,
        [CallerArgumentExpression("items")] string expr = "", [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        if (items.Any()) Fail("empty", "non-empty", message, expr, file, line);
    }

    public static void Contains<T>(T item, IEnumerable<T> items, string message = null,
        [CallerArgumentExpression("items")] string expr = "", [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        if (!items.Contains(item)) Fail($"contains {item}", "missing", message, expr, file, line);
    }
}
