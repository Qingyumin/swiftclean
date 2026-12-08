using System;

namespace SwiftClean
{
    /// <summary>
    /// 敏清 SwiftClean v3.0 核心评分引擎：「三维腾退指数 SwiftScore (0–100)」与「S / A / B / L 四级清晰分级」
    ///
    /// 分级语义铁律：
    /// - S级 (必清巨兽): 100% 开源共识无副作用纯垃圾，且物理体积显著或总分 >= 74（默认勾选）
    /// - A级 (纯净秒清): 100% 开源共识无副作用纯缓存 / WOF 内核无损压实（默认勾选）
    /// - B级 (审慎瘦身): 涉及旧安装包、测试浏览器内核、冷工作区、聊天缩略图等需知情确认项（真机默认不勾，走跨盘后悔舱）
    /// - L级 (免碰铁锁): 名单外业务目录、系统核心、聊天记录库与密码库（物理禁选）
    /// </summary>
    public static class SwiftScorer
    {
        public static ScoreBreakdown Evaluate(
            bool isLocked,
            string lockReason,
            long reclaimablePhysicalBytes,
            int idleDays,
            ReclaimChannel channel,
            bool hasReproducibleLockfile,
            int activeHandleCount,
            bool isSandboxScaled)
        {
            ScoreBreakdown res = new ScoreBreakdown();

            if (isLocked || channel == ReclaimChannel.HardLocked)
            {
                res.TotalScore = 0;
                res.VolumeScore = 0;
                res.ColdnessScore = 0;
                res.SafetyScore = 0;
                res.Grade = SwiftGrade.L;
                res.GradeBadge = "L级 · 铁锁";
                res.GradeTitle = "L级 · 免碰铁锁";
                res.OneLineSummary = string.IsNullOrEmpty(lockReason)
                    ? "安全底座硬锁保护 · 0 风险免碰"
                    : lockReason;
                res.ActionAdvice = "物理禁用勾选（绝不触碰名单外或系统核心资产）";
                return res;
            }

            // 1. 空间收益分 V (0..40)
            double mb = (double)Math.Max(0L, reclaimablePhysicalBytes) / (1024.0 * 1024.0);
            double unitDivisor = isSandboxScaled ? 0.015 : 2.5;
            double rawV = 11.5 * Math.Log10(1.0 + (mb / unitDivisor));
            int vScore = Clamp((int)Math.Round(rawV), 2, 40);

            // 2. 沉睡冷度分 C (0..35)
            // 对于 100% 纯瞬态缓存 (DirectShred)，即便今日刚产生也是纯废料，赋予保底冷度基数 14 分
            int safeDays = Math.Max(0, idleDays);
            double rawC = 35.0 * (Math.Log(1.0 + safeDays) / Math.Log(1.0 + 180.0));
            int cFloor = (!isSandboxScaled && (channel == ReclaimChannel.DirectShred || channel == ReclaimChannel.HardLinkDedup)) ? 16 : 0;
            int cScore = Clamp(Math.Max(cFloor, (int)Math.Round(rawC)), 0, 35);

            // 3. 可逆安全分 R (0..25)
            int rScore = 20;
            if (channel == ReclaimChannel.DirectShred)
            {
                rScore = hasReproducibleLockfile ? 25 : 24;
            }
            else if (channel == ReclaimChannel.WofCompress || channel == ReclaimChannel.HardLinkDedup)
            {
                rScore = 24;
            }
            else if (channel == ReclaimChannel.CrossDriveVault)
            {
                rScore = 18;
            }

            if (activeHandleCount > 0)
            {
                rScore = Math.Max(15, rScore - 2);
            }

            int total = Clamp(vScore + cScore + rScore, 1, 100);

            res.VolumeScore = vScore;
            res.ColdnessScore = cScore;
            res.SafetyScore = rScore;
            res.TotalScore = total;

            if (channel == ReclaimChannel.CrossDriveVault)
            {
                res.Grade = SwiftGrade.B;
                res.GradeBadge = string.Format("B级 · {0}分", total);
                res.GradeTitle = "B级 · 审慎瘦身";
                res.ActionAdvice = "需您确认后勾选：优先迁入跨盘后悔舱，随时可一键原路恢复";
            }
            else if (total >= 78 || (!isSandboxScaled && reclaimablePhysicalBytes >= 524288000L))
            {
                res.Grade = SwiftGrade.S;
                res.GradeBadge = string.Format("S级 · {0}分", total);
                res.GradeTitle = "S级 · 必清大户";
                res.ActionAdvice = "强烈推荐清理：开源多方验证纯垃圾，体量大且零副作用";
            }
            else
            {
                res.Grade = SwiftGrade.A;
                res.GradeBadge = string.Format("A级 · {0}分", total);
                res.GradeTitle = "A级 · 纯净秒清";
                res.ActionAdvice = "推荐勾选：开源多方验证纯缓存，随手秒清不影响电脑运行";
            }

            res.OneLineSummary = string.Format(
                "总分 {0}/100 = 空间收益 {1}/40 + 沉睡冷度 {2}/35 + 可逆安全 {3}/25",
                total, vScore, cScore, rScore);

            return res;
        }

        private static int Clamp(int val, int min, int max)
        {
            if (val < min) return min;
            if (val > max) return max;
            return val;
        }
    }
}
