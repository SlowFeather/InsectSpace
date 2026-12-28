using System;
using System.Collections.Generic;

namespace InsectSpace.Gameplay.Modules
{
    internal static class MudCommands
    {
        public const string PlayerHelp =
            "〔指令一览〕  英文不分大小写，菜单字母可直接输入。\n" +
            "  输入编号、原文或英文选项。标有“自由回答”时也可以直接说话。\n\n" +
            "〔行旅〕\n" +
            "   B 背包 bag        G 蛊虫 gu          Z 杀招 moves\n" +
            "   S 属性 stats      L 环顾 look       W 元石 stones\n" +
            "  /r 关系 relations /v 存档 save       H 帮助 help 或 ?\n" +
            "  /k 跳过 skip      /n 继续 next       回顾 review\n\n" +
            "〔试招〕\n" +
            "  /t 试招 train     /a 普攻 attack     /m 月刃 blade\n" +
            "  /d 调息 rest      /f 撤退 retreat\n" +
            "  再试一场 retry    回到学堂 return";
        public const string Help = PlayerHelp + "\n\n" +
            "〔进度〕  选定预设或跳转会替换本机进度\n" +
            "  /p 进度 progress  /n 下一页 next     /x 取消 cancel    上一页 prev\n" +
            "  /j 跳转 jump      例：/j 7 或 跳转 桥头赴约 或 jump c01s01.wait\n" +
            "  新旅程 new     再输入“新旅程 确认”或“new confirm”清档";

        public const string TerminalHelp =
            "\n\n〔终端〕\n" +
            "  :热更 :patch   构建并安装补丁（仅仓库）\n" +
            "  :安装 :apply   后接补丁 ZIP 路径，安装并重启\n" +
            "  :重载 :reload  载入已安装的补丁，保留进度\n" +
            "   Q 退出 quit / exit";

        private static readonly Dictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["/h"] = "帮助", ["/?"] = "帮助", ["/b"] = "行囊", ["/s"] = "属性",
            ["/w"] = "元石", ["/g"] = "蛊虫", ["/z"] = "杀招", ["/r"] = "关系", ["/v"] = "存档",
            ["/l"] = "环顾", ["/k"] = "跳过", ["/p"] = "进度", ["/x"] = "取消",
            ["/t"] = "train", ["/a"] = "普攻", ["/m"] = "月刃", ["/d"] = "调息",
            ["/f"] = "撤退", ["/q"] = "退出",
            ["help"] = "帮助", ["?"] = "帮助", ["？"] = "帮助",
            ["look"] = "环顾", ["continue"] = "继续", ["下一步"] = "继续",
            ["skip"] = "跳过", ["review"] = "回顾", ["recap"] = "回顾",
            ["stats"] = "属性", ["status"] = "属性", ["attributes"] = "属性", ["面板"] = "属性",
            ["relations"] = "关系", ["relationships"] = "关系", ["好感"] = "关系",
            ["bag"] = "行囊", ["inventory"] = "行囊", ["背包"] = "行囊",
            ["stones"] = "元石", ["yuanshi"] = "元石", ["wallet"] = "元石", ["gu"] = "蛊虫", ["蛊"] = "蛊虫",
            ["moves"] = "杀招",
            ["save"] = "存档", ["new"] = "新旅程",
            ["progress"] = "进度", ["presets"] = "进度", ["测试进度"] = "进度",
            ["prev"] = "上一页", ["previous"] = "上一页", ["cancel"] = "取消", ["返回"] = "取消",
            ["atk"] = "普攻", ["moonblade"] = "月刃", ["flee"] = "撤退", ["试招"] = "train", ["开始试招"] = "train",
            ["quit"] = "退出", ["exit"] = "退出"
        };

        // Story commands are defined with their choices in the chapter resource.
        private static readonly Dictionary<string, string> Choices = new Dictionary<string, string>
        {
            ["普攻"] = "attack", ["月刃"] = "blade", ["调息"] = "rest", ["撤退"] = "retreat",
            ["再试一场"] = "retry", ["回到学堂"] = "return"
        };

        public static string EnglishChoice(string choice) => Choices.TryGetValue(choice, out string alias) ? alias : null;

        public static string Resolve(string input, bool menu)
        {
            if (input.StartsWith("／", StringComparison.Ordinal)) input = "/" + input.Substring(1);
            if (input.Length == 1 && "hbsgzwlqHBSGZWLQ".IndexOf(input[0]) >= 0) input = "/" + input;
            if (Aliases.TryGetValue(input, out string command)) return command;
            if (input.Equals("next", StringComparison.OrdinalIgnoreCase) || input.Equals("/n", StringComparison.OrdinalIgnoreCase))
                return menu ? "下一页" : "继续";
            if (input.Equals("/j", StringComparison.OrdinalIgnoreCase)) return "跳转";
            if (input.StartsWith("/j ", StringComparison.OrdinalIgnoreCase)) return "跳转 " + input.Substring(3).Trim();
            if (input.Equals("jump", StringComparison.OrdinalIgnoreCase)) return "跳转";
            if (input.StartsWith("jump ", StringComparison.OrdinalIgnoreCase)) return "跳转 " + input.Substring(5).Trim();
            if (input.StartsWith("new ", StringComparison.OrdinalIgnoreCase) &&
                input.Substring(4).Trim().Equals("confirm", StringComparison.OrdinalIgnoreCase)) return "新旅程 确认";
            return input;
        }

        public static bool Matches(string input, string choice) =>
            input == choice || input.Equals(EnglishChoice(choice), StringComparison.OrdinalIgnoreCase);

        public static bool IsBattleAction(string input) => input.Equals("train", StringComparison.OrdinalIgnoreCase) ||
            Matches(input, "普攻") || Matches(input, "月刃") || Matches(input, "调息") ||
            Matches(input, "撤退") || Matches(input, "再试一场") || Matches(input, "回到学堂");
    }
}
