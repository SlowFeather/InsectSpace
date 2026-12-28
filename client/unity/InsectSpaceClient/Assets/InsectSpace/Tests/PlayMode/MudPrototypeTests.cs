using System.Collections;
using System.Linq;
using InsectSpace.Client;
using InsectSpace.Contracts;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace InsectSpace.Tests
{
    public sealed class MudPrototypeTests
    {
        [UnityTest]
        public IEnumerator HomeUsesCurrentChoicesAndRestoresWorldOnTestJump()
        {
            var root = new GameObject("MUD test bootstrap");
            var boot = root.AddComponent<InsectSpaceBootstrap>();
            try
            {
                float deadline = Time.realtimeSinceStartup + 30;
                while (!boot.Ready && boot.LastError == null && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.IsTrue(boot.Ready, boot.LastError ?? boot.Stage);
                GameObject home;
                while ((home = GameObject.Find("InsectSpace MUD Home")) == null &&
                       boot.LastError == null && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.NotNull(home, boot.LastError);
                var command = home.GetComponentsInChildren<InputField>().Single();
                var log = home.GetComponentsInChildren<Text>().Single(t => t.name == "Conversation text");
                var stats = home.GetComponentsInChildren<Text>().Single(t => t.name == "Attributes text");
                void Click(string name)
                {
                    var button = home.GetComponentsInChildren<Button>().Single(b => b.name == name);
                    Assert.IsTrue(button.IsInteractable(), name);
                    button.onClick.Invoke();
                }
                void Type(string value)
                {
                    command.text = value;
                    command.onSubmit.Invoke(value);
                    Assert.IsEmpty(command.text);
                }
                StringAssert.Contains("元石 0 枚", stats.text);
                StringAssert.Contains("背包  空", stats.text);
                StringAssert.DoesNotContain("蛊虫", stats.text);
                StringAssert.DoesNotContain("试招", stats.text);
                StringAssert.DoesNotContain("未接入", stats.text);
                StringAssert.DoesNotContain("空窍容量", stats.text);
                string opening = log.text;
                deadline = Time.realtimeSinceStartup + 7;
                while (log.text == opening && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.AreNotEqual(opening, log.text);
                Assert.IsFalse(home.GetComponentsInChildren<Button>().Any(b => b.name.StartsWith("1.")));
                Click("跳过");
                Click("3. 细竹环");
                Click("跳过");
                StringAssert.Contains("【系统提示】获得 小包干粮 x 1、入典名牌 x 1、细竹环 x 1", log.text);
                Type("/b");
                StringAssert.Contains("〔行囊 · 本机预览〕", log.text);
                StringAssert.Contains("元石  20 枚", log.text);
                StringAssert.Contains("元石 20 枚", stats.text);
                StringAssert.Contains("背包  小包干粮、入典名牌、细竹环", stats.text);
                Type("想先学会照明<size=100>");
                StringAssert.Contains("想先学会照明", log.text);
                StringAssert.DoesNotContain("<size=100>", log.text);
                Click("跳过");
                Click("1. 我等你");
                Click("关系");
                StringAssert.Contains("待履约", log.text);
                StringAssert.DoesNotContain("信任", stats.text);
                Click("跳过");
                StringAssert.Contains("地下暗河", log.text);
                Click("2. 先扶少年上岸");
                Click("跳过");
                StringAssert.Contains("河水到膝", log.text);
                Click("1. 绕到下游走浅处");
                StringAssert.Contains("青石边", log.text);
                Click("跳过");
                Click("1. 沿石坎横挪一步");
                Click("跳过");
                StringAssert.Contains("浅水里", log.text);
                Click("1. 再往前走一步");
                StringAssert.Contains("岸边", log.text);
                Click("1. 拨开花枝，抬脚上岸");
                Click("跳过");
                StringAssert.Contains("月兰花海", log.text);
                Click("1. 往前走一步");
                Click("跳过");
                StringAssert.Contains("第一步", log.text);
                Click("2. 一口气往前赶");
                StringAssert.DoesNotContain("空窍容量", stats.text);
                Click("2. 一口气往前赶");
                Click("跳过");
                StringAssert.Contains("开窍仪式", log.text);
                StringAssert.DoesNotContain("空窍容量", stats.text);
                Click("2. 收劲，凝神内视");
                StringAssert.DoesNotContain("空窍容量", stats.text);
                Click("跳过");
                StringAssert.Contains("近岸登记", log.text);
                StringAssert.Contains("等资质", stats.text);
                StringAssert.Contains("空窍容量", stats.text);
                StringAssert.DoesNotContain("蛊虫", stats.text);
                Click("1. 帮忙收齐散页");
                Click("跳过");
                StringAssert.Contains("【系统提示】获得 学堂报到帖 x 1", log.text);
                StringAssert.Contains("桥头赴约", log.text);
                Click("测试进度");
                Click("下一页");
                Click("7. 桥头赴约");
                Click("跳过");
                Type("等禾生");
                Click("跳过");
                StringAssert.Contains("禾生邀约", log.text);
                Click("关系");
                StringAssert.Contains("已履约", log.text);
                Type("jump 10");
                Assert.AreEqual(SessionPhase.Battle, boot.Context.Session.Phase);
                StringAssert.Contains("元石 55 枚", stats.text);
                StringAssert.Contains("\n蛊虫  月光蛊 ×1（借用）", stats.text);
                StringAssert.Contains("试招生命", stats.text);
                Click("2. 月刃");
                Type("／G");
                StringAssert.Contains("冷却 60 帧", log.text);
                Click("测试进度");
                Click("取消");
                Assert.AreEqual(SessionPhase.Battle, boot.Context.Session.Phase);
                Type("跳转 1");
                Assert.AreEqual(SessionPhase.World, boot.Context.Session.Phase);
                StringAssert.DoesNotContain("蛊虫", stats.text);
                StringAssert.DoesNotContain("空窍容量", stats.text);
                StringAssert.Contains("背包  空", stats.text);
                StringAssert.Contains("雨后清晨", log.text);
                Assert.AreEqual(1, home.GetComponentsInChildren<Canvas>().Length);
            }
            finally { Object.Destroy(root); }
            yield return null;
        }
    }
}
