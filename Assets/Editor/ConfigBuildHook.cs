using System;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace PetParty.EditorTools
{
    /// <summary>
    /// 构建前钩子：保证包里的 .bytes 与当前 CSV/生成代码一致。
    ///
    /// 做三件事：
    ///   1) 重新解析所有 CSV（类型错误/主键重复直接中断构建）；
    ///   2) 检查生成代码是否过期（过期要求先 Rebuild All，避免"代码 hash 旧、二进制 hash 新"）；
    ///   3) 重导二进制文件（内容不变则跳过，避免无意义 diff）。
    ///
    /// 为什么不在构建钩子里生成 .cs：此时脚本已经编译完，新生成的代码不会参与本次构建，
    /// 反而更容易制造不一致。构建钩子只负责"证明一致 + 刷新二进制"。
    /// </summary>
    public sealed class ConfigBuildHook : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            try
            {
                ConfigExporter.RebuildBinaryOnly(throwOnError: true, refresh: false);
            }
            catch (Exception e)
            {
                throw new BuildFailedException("[Config] 配置表构建前校验失败：\n" + e.Message);
            }
        }
    }
}
