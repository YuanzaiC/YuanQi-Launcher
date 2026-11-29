namespace PCLCS;

public static class LaunchUtils {

    /// <summary>
    /// 返回补丁文件路径。随启动器分发的文件直接使用，只有文件缺失时才从程序集内释放。
    /// </summary>
    /// <param name="patchFilePath">补丁文件在程序集内的路径</param>
    /// <param name="outputDirectory">内嵌资源需要释放时的输出目录</param>
    public static string ExtractPatch(string patchFilePath, string outputDirectory) {
        string externalPath = Path.Combine(Paths.Base, "Resources", patchFilePath);
        if (FileUtils.Exists(externalPath)) {
            Logger.Trace($"使用随启动器分发的补丁文件：{externalPath}");
            return externalPath;
        }

        Logger.Info($"选定的资源 {patchFilePath} 输出路径：{outputDirectory}");
        lock (ExtractPatchLock) { // 避免 OptiFine 和 Forge 安装时同时释放导致冲突
            try {
                FileUtils.ExtractResources(patchFilePath, Path.Combine(outputDirectory, PathUtils.GetLastPart(patchFilePath)), typeof(LaunchUtils));
            } catch (Exception ex) {
                if (!FileUtils.Exists(outputDirectory)) throw new FileNotFoundException($"释放 {patchFilePath} 失败", ex);
                Logger.Warn(ex, $"{patchFilePath} 文件重新释放失败，将尝试更换文件名重新生成");
                patchFilePath = Path.Combine(outputDirectory, $"{PathUtils.GetFileNameWithoutExtension(patchFilePath)}2.{PathUtils.GetExtension(patchFilePath)}");
                try {
                    FileUtils.ExtractResources(patchFilePath, Path.Combine(outputDirectory, PathUtils.GetLastPart(patchFilePath)), typeof(LaunchUtils));
                } catch (Exception ex2) {
                    throw new FileNotFoundException($"释放 {patchFilePath} 最终尝试失败", ex2);
                }
            }
        }
        return Path.Combine(outputDirectory, PathUtils.GetLastPart(patchFilePath));
    }

    private static readonly object ExtractPatchLock = new();
}
