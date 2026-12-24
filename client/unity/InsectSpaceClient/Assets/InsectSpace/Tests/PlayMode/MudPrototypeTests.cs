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
                yield return null;
                var home = GameObject.Find("InsectSpace MUD Home");
                Assert.NotNull(home);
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
                Click("跳过");
                Click("3. 细竹环");
                Type("想先学会照明<size=100>");
                StringAssert.Contains("想先学会照明", log.text);
                StringAssert.DoesNotContain("<size=100>", log.text);
                Click("1. 我等你");
                StringAssert.Contains("待履约", stats.text);
                Click("测试进度");
                Click("下一页");
                Click("7. 桥头赴约");
                Type("等禾生");
                StringAssert.Contains("已履约", stats.text);
                StringAssert.Contains("禾生邀约", log.text);
                Type("跳转 10");
                Assert.AreEqual(SessionPhase.Battle, boot.Context.Session.Phase);
                Click("2. 月刃");
                Click("测试进度");
                Click("取消");
                Assert.AreEqual(SessionPhase.Battle, boot.Context.Session.Phase);
                Type("跳转 1");
                Assert.AreEqual(SessionPhase.World, boot.Context.Session.Phase);
                StringAssert.Contains("无约定", stats.text);
                StringAssert.Contains("雨后清晨", log.text);
                Assert.AreEqual(1, home.GetComponentsInChildren<Canvas>().Length);
            }
            finally { Object.Destroy(root); }
            yield return null;
        }
    }
}
