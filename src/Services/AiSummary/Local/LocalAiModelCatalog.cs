using System.IO;

namespace Game_Daily_Routine_Launcher;

internal static class LocalAiModelCatalog
{
    private static string DirectoryPath => Path.Combine(AppContext.BaseDirectory, "models");
    public static string GetServerPath(string installDirectory) =>
        Path.Combine(installDirectory, "components", "llama.cpp", "llama-server.exe");

    public static IReadOnlyList<string> ListModels() =>
        Directory.Exists(DirectoryPath)
            ? Directory.EnumerateFiles(DirectoryPath, "*.gguf")
                .Select(Path.GetFileName)
                .OfType<string>()
                .Where(IsModelFileName)
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToArray()
            : [];

    public static string ResolveModelPath(string installDirectory, string fileName)
    {
        if (!IsModelFileName(fileName))
            throw new InvalidOperationException("请选择安装目录 models 文件夹中的本地 GGUF 模型。");

        var path = Path.Combine(installDirectory, "models", fileName);
        if (!File.Exists(path))
            throw new InvalidOperationException($"本地 AI 模型文件不存在：{fileName}");

        return path;
    }

    private static bool IsModelFileName(string? fileName) =>
        !string.IsNullOrWhiteSpace(fileName) &&
        fileName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
        string.Equals(fileName, Path.GetFileName(fileName), StringComparison.Ordinal) &&
        fileName.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase) &&
        !fileName.StartsWith("mmproj", StringComparison.OrdinalIgnoreCase);
}
