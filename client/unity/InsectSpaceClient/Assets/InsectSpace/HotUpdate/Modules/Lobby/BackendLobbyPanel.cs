using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using InsectSpace.Client;
using InsectSpace.Contracts;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using YooAsset;
using YooSceneHandle = YooAsset.SceneHandle;

namespace InsectSpace.Gameplay.Modules
{
    internal sealed class BackendLobbyPanel : MonoBehaviour
    {
        private BootContext context;
        private BackendHttpClient client;
        private RectTransform statsArea;
        private RectTransform chatArea;
        private RectTransform actionsArea;
        private RectTransform commandChoices;
        private Text title;
        private Text status;
        private Text stats;
        private Text conversation;
        private InputField phone;
        private InputField code;
        private InputField command;
        private Button requestCode;
        private Button login;
        private Button enterWorld;
        private Button resume;
        private Button logout;
        private Button sendCommand;
        private readonly List<Button> choiceButtons = new List<Button>();
        private readonly List<Button> quickCommands = new List<Button>();
        private readonly List<string> onlineTranscript = new List<string>();
        private MudPrototypeSession localMud;
        private BackendSessionCache sessionCache;
        private Font uiFont;
        private ScrollRect transcriptScroll;
        private ScrollRect statsScroll;
        private Scene loadedWorldScene;
        private LoginResponse identity;
        private bool busy;
        private bool worldLoading;
        private YooSceneHandle worldScene;
        private GameObject ownedEvents;
        private string token;
        private Canvas homeCanvas;
        private Vector2 lastSize;
        private bool portrait;

        public bool Busy => busy;
        public string LastError { get; private set; }
        public bool WorldSceneLoaded => worldScene != null && worldScene.IsValid && worldScene.SceneObject.isLoaded;
        public bool RestoredFromCache { get; private set; }
        public bool HasCachedSession => sessionCache != null && sessionCache.Exists;

        public void Initialize(BootContext value, MudPrototypeSession localSession)
        {
            context = value ?? throw new ArgumentNullException(nameof(value));
            localMud = localSession;
            client = new BackendHttpClient(this);
            BuildUi();
            if (context.Configuration.localSmokeMode)
            {
                RenderLocalTranscript();
                return;
            }
            AppendOnline("ONLINE MUD · 请先完成真实身份验证。");
            AppendOnline("连接或鉴权失败时保持在线错误状态，不切换到本地角色、剧情或战斗。");
            if (!string.IsNullOrWhiteSpace(context.Configuration.identityUrl))
                sessionCache = new BackendSessionCache(context.Configuration.identityUrl);
            RefreshUi();
            RestoreCachedSession();
        }

        private void Update()
        {
            if (lastSize != homeCanvas.pixelRect.size)
            {
                ApplyResponsiveLayout();
                if (localMud != null)
                {
                    RefreshLocalChoices();
                    RefreshUi();
                }
            }
            if (localMud == null) RefreshUi();
            else if (localMud.TickNarration(Time.unscaledDeltaTime)) RenderLocalTranscript();
        }

        private void BuildUi()
        {
            EnsureEventSystem();
            uiFont = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "Noto Sans CJK SC", "Arial" }, 18);
            var canvasObject = new GameObject("InsectSpace MUD Home Canvas");
            canvasObject.transform.SetParent(transform, false);
            homeCanvas = canvasObject.AddComponent<Canvas>();
            homeCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            homeCanvas.sortingOrder = 100;
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.45f;
            canvasObject.AddComponent<GraphicRaycaster>();

            var background = Panel(canvasObject.transform, "MUD ink", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                new Color(0.055f, 0.065f, 0.065f, 1f));
            title = Label(background.transform, "INSECT SPACE  /  MUD", 40, TextAnchor.MiddleLeft);
            title.color = new Color(0.92f, 0.8f, 0.56f);
            status = Label(background.transform, "", 23, TextAnchor.MiddleRight);
            status.color = new Color(0.68f, 0.77f, 0.74f);
            statsArea = Panel(background.transform, "Character ledger", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                new Color(0.105f, 0.12f, 0.115f, 1f)).GetComponent<RectTransform>();
            statsScroll = BuildScroll(statsArea, "Attributes", out stats);
            chatArea = Panel(background.transform, "Dialogue", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                new Color(0.075f, 0.085f, 0.082f, 1f)).GetComponent<RectTransform>();
            transcriptScroll = BuildScroll(chatArea, "Conversation", out conversation);
            conversation.supportRichText = localMud != null;
            conversation.lineSpacing = 1.1f;
            actionsArea = Panel(background.transform, "Commands", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                new Color(0.09f, 0.105f, 0.1f, 1f)).GetComponent<RectTransform>();
            commandChoices = new GameObject("Available dialogue choices", typeof(RectTransform)).GetComponent<RectTransform>();
            commandChoices.SetParent(actionsArea, false);
            command = Input(actionsArea, "输入选项或指令", 16);
            command.gameObject.name = "MUD command";
            command.characterLimit = 64;
            command.onSubmit.AddListener(_ => SubmitCommand());
            sendCommand = Button(actionsArea, "发言", 16, SubmitCommand);
            if (localMud != null)
            {
                for (int i = 0; i < MudPrototypeSession.PageSize; i++)
                {
                    int index = i;
                    choiceButtons.Add(Button(commandChoices, "", 18, () => ChooseLocal(index)));
                }
                for (int i = 0; i < 3; i++)
                {
                    int index = i;
                    quickCommands.Add(Button(commandChoices, "", 18, () => SendQuickCommand(index)));
                }
            }

            phone = Input(actionsArea, "手机号（带国家区号，以 + 开头）", 16);
            phone.gameObject.name = "PhoneNumber";
            code = Input(actionsArea, "验证码（白名单可留空）", 16);
            code.gameObject.name = "VerificationCode";
            requestCode = Button(actionsArea, "获取验证码", 15, RequestPhoneCode);
            login = Button(actionsArea, "手机号登录", 15, Login);
            enterWorld = Button(actionsArea, "进入世界", 15, EnterWorld);
            resume = Button(actionsArea, "重试 Token 登录", 15, RestoreCachedSession);
            logout = Button(actionsArea, "退出登录 / 清除缓存", 15, Logout);
            ApplyResponsiveLayout();
        }

        private ScrollRect BuildScroll(RectTransform parent, string name, out Text text)
        {
            var viewportObject = new GameObject(name + " viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            viewportObject.transform.SetParent(parent, false);
            var viewport = viewportObject.GetComponent<RectTransform>();
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(18f, 18f);
            viewport.offsetMax = new Vector2(-18f, -18f);
            viewportObject.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.001f);

            text = Label(viewport, "", 34, TextAnchor.UpperLeft);
            text.name = name + " text";
            var content = text.rectTransform;
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            var scroll = parent.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            return scroll;
        }

        private void ApplyResponsiveLayout()
        {
            if (statsArea == null) return;
            lastSize = homeCanvas.pixelRect.size;
            portrait = lastSize.x / Mathf.Max(1, lastSize.y) < 0.82f;
            title.fontSize = portrait ? 34 : 29;
            status.fontSize = portrait ? 24 : 20;
            Stretch(title.rectTransform, new Vector2(0.02f, 0.94f), new Vector2(0.62f, 0.995f),
                new Vector2(12f, 0f), new Vector2(-5f, 0f));
            Stretch(status.rectTransform, new Vector2(0.62f, 0.94f), new Vector2(0.98f, 0.995f),
                new Vector2(5f, 0f), new Vector2(-12f, 0f));

            if (portrait)
            {
                Stretch(statsArea, new Vector2(0.02f, 0.74f), new Vector2(0.98f, 0.93f), Vector2.zero, Vector2.zero);
                Stretch(chatArea, new Vector2(0.02f, 0.23f), new Vector2(0.98f, 0.73f), Vector2.zero, Vector2.zero);
                Stretch(actionsArea, new Vector2(0.02f, 0.015f), new Vector2(0.98f, 0.22f), Vector2.zero, Vector2.zero);
                stats.fontSize = 31;
                conversation.fontSize = 37;
            }
            else
            {
                Stretch(statsArea, new Vector2(0.02f, 0.07f), new Vector2(0.315f, 0.92f), Vector2.zero, Vector2.zero);
                Stretch(chatArea, new Vector2(0.33f, 0.26f), new Vector2(0.98f, 0.92f), Vector2.zero, Vector2.zero);
                Stretch(actionsArea, new Vector2(0.33f, 0.015f), new Vector2(0.98f, 0.25f), Vector2.zero, Vector2.zero);
                stats.fontSize = 20;
                conversation.fontSize = 24;
            }

            int inputSize = portrait ? 30 : 20;
            command.textComponent.fontSize = inputSize;
            ((Text)command.placeholder).fontSize = inputSize - 4;
            phone.textComponent.fontSize = code.textComponent.fontSize = portrait ? 27 : 19;
            ((Text)phone.placeholder).fontSize = ((Text)code.placeholder).fontSize = portrait ? 24 : 16;
            SetButtonFontSize(sendCommand, portrait ? 28 : 20);
            SetButtonFontSize(requestCode, portrait ? 25 : 18);
            SetButtonFontSize(login, portrait ? 25 : 18);
            SetButtonFontSize(enterWorld, portrait ? 25 : 18);
            SetButtonFontSize(resume, portrait ? 24 : 17);
            SetButtonFontSize(logout, portrait ? 24 : 17);
            Stretch(commandChoices, new Vector2(0.02f, 0.30f), new Vector2(0.98f, 0.98f),
                new Vector2(6f, 0f), new Vector2(-6f, 0f));
            Place(command.GetComponent<RectTransform>(), new Vector2(0.02f, 0.04f), new Vector2(0.72f, 0.27f),
                new Vector2(10f, 0f), Vector2.zero);
            Place(sendCommand.GetComponent<RectTransform>(), new Vector2(0.74f, 0.04f), new Vector2(0.98f, 0.27f),
                Vector2.zero, new Vector2(-10f, 0f));

            Place(phone.GetComponent<RectTransform>(), new Vector2(0.02f, 0.62f), new Vector2(0.56f, 0.93f),
                new Vector2(10f, 0f), Vector2.zero);
            Place(code.GetComponent<RectTransform>(), new Vector2(0.58f, 0.62f), new Vector2(0.98f, 0.93f),
                Vector2.zero, new Vector2(-10f, 0f));
            Place(requestCode.GetComponent<RectTransform>(), new Vector2(0.02f, 0.32f), new Vector2(0.28f, 0.59f),
                new Vector2(10f, 0f), Vector2.zero);
            Place(login.GetComponent<RectTransform>(), new Vector2(0.30f, 0.32f), new Vector2(0.56f, 0.59f),
                Vector2.zero, Vector2.zero);
            Place(enterWorld.GetComponent<RectTransform>(), new Vector2(0.58f, 0.32f), new Vector2(0.98f, 0.59f),
                Vector2.zero, new Vector2(-10f, 0f));
            Place(resume.GetComponent<RectTransform>(), new Vector2(0.02f, 0.04f), new Vector2(0.48f, 0.30f),
                new Vector2(10f, 0f), Vector2.zero);
            Place(logout.GetComponent<RectTransform>(), new Vector2(0.52f, 0.04f), new Vector2(0.98f, 0.30f),
                Vector2.zero, new Vector2(-10f, 0f));
            UpdateTranscriptHeight();
            transcriptScroll.verticalNormalizedPosition = 0f;
            ResizeStats();
        }

        private void RefreshUi()
        {
            if (context == null) return;
            bool local = context.Configuration.localSmokeMode;
            title.text = local ? "LOCAL MUD   /   " + localMud.Location : "INSECT SPACE  /  ONLINE MUD";
            status.text = local
                ? (localMud.AutoSaving ? "本机自动存档" : "本机存档不可用")
                : context.Configuration.localBackendMode ? "在线开发环境 · 后端权威" : "在线会话 · 后端权威";

            phone.gameObject.SetActive(!local);
            code.gameObject.SetActive(!local);
            requestCode.gameObject.SetActive(!local);
            login.gameObject.SetActive(!local);
            enterWorld.gameObject.SetActive(!local);
            resume.gameObject.SetActive(!local);
            logout.gameObject.SetActive(!local);
            command.gameObject.SetActive(local);
            sendCommand.gameObject.SetActive(local);
            commandChoices.gameObject.SetActive(local);
            string attributes = local ? FormatLocalStats() : FormatOnlineStats();
            if (attributes != stats.text)
            {
                stats.text = attributes;
                ResizeStats();
            }
            if (local) return;
            phone.interactable = code.interactable = !busy && context.Session.Phase == SessionPhase.SignedOut;
            requestCode.interactable = !busy && context.Session.Phase == SessionPhase.SignedOut &&
                !string.IsNullOrWhiteSpace(context.Configuration.identityUrl);
            login.interactable = requestCode.interactable;
            enterWorld.interactable = !busy && !worldLoading && context.Session.Phase == SessionPhase.Lobby && identity != null;
            resume.interactable = !busy && HasCachedSession && context.Session.Phase == SessionPhase.SignedOut;
            logout.interactable = !busy && (HasCachedSession || identity != null);
        }

        private string FormatLocalStats()
        {
            var rules = localMud.PracticeRules;
            if (rules == null) return localMud.StatusPanel;
            var battle = localMud.Battle;
            int hp = battle?.PlayerHp ?? rules.PlayerMaxHp;
            int essence = battle?.Resource ?? rules.MaxResource;
            string gap = portrait ? "\n" : "\n\n";
            return localMud.StatusPanel + gap +
                "试招生命 " + hp + "/" + rules.PlayerMaxHp + "    真元 " + essence + "/" + rules.MaxResource +
                (battle == null ? "" : "    草人 " + battle.MonsterHp + "    帧 " + battle.Frame) + "\n" +
                "普攻 " + rules.AutoAttackDamage + "    月刃 " + rules.MoonBladeDamage +
                "    消耗 " + rules.MoonBladeResourceCost + "    冷却 " + (battle?.MoonBladeCooldown ?? 0) + " 帧";
        }

        private string FormatOnlineStats()
        {
            string player = identity == null ? "未验证" : identity.playerId.ToString();
            string realm = identity == null ? "未验证" : identity.homeRealmId;
            string route = context.Session.Route == null ? "未进入世界" : context.Session.Route.InstanceId;
            return "角色 ID：" + player + "\n归属区：" + realm + "\n生命：等待角色服务\n真元 / 元海：等待角色服务\n" +
                "境界 / 资质：等待角色服务\n元石 / 蛊虫：等待角色服务\n攻击 / 防御 / 速度 / 暴击：等待角色服务\n装备 / 道痕：等待角色服务\n世界实例：" + route;
        }

        private void SubmitCommand()
        {
            if (localMud == null || string.IsNullOrWhiteSpace(command.text)) return;
            string value = command.text;
            command.text = "";
            localMud.Submit(value);
            RenderLocalTranscript();
        }

        private static readonly string[] StoryTools = { "跳过", "关系", "测试进度" };
        private static readonly string[] ProgressTools = { "上一页", "下一页", "取消" };

        private void SendQuickCommand(int index)
        {
            localMud.Submit((localMud.SelectingProgress ? ProgressTools : StoryTools)[index]);
            RenderLocalTranscript();
        }

        private void RefreshLocalChoices()
        {
            var choices = localMud.Choices;
            bool menu = localMud.SelectingProgress;
            int size = portrait ? 31 : 20;
            ((Text)command.placeholder).text = localMud.FreeReply ? "自由回答 · 最多 64 字" :
                menu ? "进度编号或节点 ID" : "选项编号、原文或指令";
            int rows = choices.Count > 3 ? 2 : 1;
            for (int i = 0; i < choiceButtons.Count; i++)
            {
                var button = choiceButtons[i];
                button.gameObject.SetActive(i < choices.Count);
                if (i >= choices.Count) continue;
                int row = i / 3;
                float step = 0.67f / rows;
                PositionCommand(button, (localMud.FirstNumber + i) + ". " + choices[i], size, i % 3,
                    Math.Min(3, choices.Count - row * 3), 1f - step * (row + 1), 1f - step * row);
            }
            int toolCount = localMud.CanSelectProgress ? 3 : 2;
            for (int i = 0; i < quickCommands.Count; i++)
            {
                var button = quickCommands[i];
                button.gameObject.SetActive(i < toolCount);
                if (i >= toolCount) continue;
                PositionCommand(button, (menu ? ProgressTools : StoryTools)[i], size - 2, i, toolCount, 0f, 0.32f);
                button.interactable = menu
                    ? (i == 0 ? localMud.HasPreviousPage : i == 1 ? localMud.HasNextPage : true)
                    : i != 0 || localMud.CanSkip;
                button.image.color = new Color(0.14f, 0.17f, 0.16f);
                button.GetComponentInChildren<Text>().color = button.interactable
                    ? new Color(0.77f, 0.85f, 0.82f) : Color.gray;
            }
        }

        private static void PositionCommand(Button button, string label, int size, int column, int columns,
            float bottom, float top)
        {
            button.name = label;
            var text = button.GetComponentInChildren<Text>();
            text.text = label;
            text.fontSize = size;
            Stretch(button.GetComponent<RectTransform>(), new Vector2((float)column / columns, bottom),
                new Vector2((float)(column + 1) / columns, top), new Vector2(4f, 3f), new Vector2(-4f, -3f));
        }

        private void ChooseLocal(int index)
        {
            command.text = "";
            localMud.Submit((localMud.FirstNumber + index).ToString());
            RenderLocalTranscript();
        }

        private void RenderLocalTranscript()
        {
            if (localMud == null) return;
            RefreshLocalChoices();
            RefreshUi();
            var lines = new StringBuilder();
            foreach (string line in localMud.Transcript)
            {
                if (lines.Length > 0) lines.Append("\n\n");
                // Only the presentation layer can emit Unity rich text, including for echoed replies.
                string plain = line.Replace('<', '＜').Replace('>', '＞');
                int end = plain.StartsWith("〔", StringComparison.Ordinal) ? plain.IndexOf('〕') : -1;
                if (end >= 0)
                    lines.Append("<color=#EACA90>").Append(plain, 0, end + 1).Append("</color>").Append(plain.Substring(end + 1));
                else if (plain.StartsWith("【系统提示】", StringComparison.Ordinal))
                    lines.Append("<color=#EACA90>").Append(plain).Append("</color>");
                else if (plain.StartsWith("我：", StringComparison.Ordinal))
                    lines.Append("<color=#8BD6BC>").Append(plain).Append("</color>");
                else lines.Append(plain);
            }
            conversation.text = lines.ToString();
            UpdateTranscriptHeight();
            transcriptScroll.StopMovement();
            transcriptScroll.verticalNormalizedPosition = 0f;
        }

        private void AppendOnline(string line)
        {
            if (onlineTranscript.Count >= 100) onlineTranscript.RemoveAt(0);
            onlineTranscript.Add(line);
            RefreshOnlineTranscript();
        }

        private void RefreshOnlineTranscript()
        {
            if (conversation == null) return;
            conversation.text = string.Join("\n\n", onlineTranscript);
            UpdateTranscriptHeight();
            if (transcriptScroll != null) transcriptScroll.verticalNormalizedPosition = 0f;
        }

        private void UpdateTranscriptHeight()
        {
            if (conversation == null) return;
            Canvas.ForceUpdateCanvases();
            float height = Mathf.Max(120f, conversation.preferredHeight + 26f);
            conversation.rectTransform.sizeDelta = new Vector2(0f, height);
            transcriptScroll.vertical = height > transcriptScroll.viewport.rect.height;
        }

        private void ResizeStats()
        {
            float height = stats.preferredHeight + 8f;
            stats.rectTransform.sizeDelta = new Vector2(0f, height);
            statsScroll.vertical = height > statsScroll.viewport.rect.height;
            if (!statsScroll.vertical) statsScroll.verticalNormalizedPosition = 1f;
        }

        private void RequestPhoneCode()
        {
            if (busy) return;
            if (string.IsNullOrWhiteSpace(phone.text)) { SetOnlineError("请先填写手机号。"); return; }
            busy = true; LastError = null; SetOnlineError("正在请求验证码...");
            client.Post<PhoneCodeResponse>(context.Configuration.identityUrl, "v1/identity/phone/code",
                new PhoneCodeRequest { phoneNumber = NormalizePhoneInput(phone.text) }, null,
                result =>
                {
                    busy = false;
                    if (!string.IsNullOrEmpty(result.developmentCode)) code.text = result.developmentCode;
                    SetOnlineError(string.IsNullOrEmpty(result.developmentCode)
                        ? "验证码已发送，请查看短信。"
                        : "DEV/TEST：测试验证码已填入，未发送真实短信。");
                    RefreshUi();
                }, Failure);
        }

        private void Login()
        {
            if (busy) return;
            if (string.IsNullOrWhiteSpace(phone.text)) { SetOnlineError("请先填写手机号。"); return; }
            busy = true; LastError = null; SetOnlineError("正在登录...");
            client.Post<LoginResponse>(context.Configuration.identityUrl, "v1/identity/phone/login",
                new PhoneLoginRequest { phoneNumber = NormalizePhoneInput(phone.text), code = string.IsNullOrWhiteSpace(code.text) ? null : code.text.Trim() }, null,
                result =>
                {
                    busy = false;
                    try
                    {
                        if (result.playerId <= 0 || string.IsNullOrWhiteSpace(result.sessionToken) || string.IsNullOrWhiteSpace(result.homeRealmId))
                            throw new InvalidOperationException("登录响应不完整。");
                        context.Session.Authenticated(result.playerId);
                        identity = result; token = result.sessionToken; code.text = "";
                        RestoredFromCache = false;
                        bool saved = sessionCache != null && sessionCache.Save(token, result.expiresAt);
                        SetOnlineError(saved ? "登录成功，Token 已缓存。" : "登录成功；本机安全缓存不可用，下次需重新登录。");
                        AppendOnline("身份验证成功。等待你明确选择“进入世界”以请求服务端路由。");
                    }
                    catch (Exception exception) { Failure(exception.Message); }
                    RefreshUi();
                }, Failure);
        }

        private void RestoreCachedSession()
        {
            if (busy || context.Session.Phase != SessionPhase.SignedOut || sessionCache == null || !sessionCache.TryLoad(out var cached)) return;
            busy = true; LastError = null; SetOnlineError("正在校验本机 Token...");
            client.Post<SessionProfileResponse>(context.Configuration.identityUrl, "v1/identity/session/login", new EmptyRequest(), cached,
                profile =>
                {
                    if (profile.playerId <= 0 || string.IsNullOrWhiteSpace(profile.homeRealmId) ||
                        !DateTimeOffset.TryParse(profile.expiresAt, out var expires) || expires <= DateTimeOffset.UtcNow)
                    { sessionCache.Clear(); Failure("Token 校验响应无效，请重新登录。"); return; }
                    context.Session.Authenticated(profile.playerId);
                    identity = new LoginResponse { sessionToken = cached, playerId = profile.playerId, homeRealmId = profile.homeRealmId, expiresAt = profile.expiresAt };
                    token = cached; RestoredFromCache = true; busy = false;
                    sessionCache.Save(cached, profile.expiresAt);
                    SetOnlineError("Token 自动登录成功；有效期至 " + expires.ToLocalTime().ToString("yyyy-MM-dd HH:mm"));
                    RefreshUi();
                }, failed =>
                {
                    if (failed.Status == 401 || failed.Status == 403)
                    { sessionCache.Clear(); Failure("Token 已过期或撤销，请重新登录。"); }
                    else Failure("Token 校验暂时失败，缓存已保留，请重试。");
                });
        }

        private void Logout()
        {
            if (busy) return;
            string toRevoke = token;
            if (string.IsNullOrEmpty(toRevoke)) sessionCache?.TryLoad(out toRevoke);
            if (string.IsNullOrEmpty(toRevoke)) { ClearLocalSession(); return; }
            busy = true;
            client.Post<RevokeResponse>(context.Configuration.identityUrl, "v1/identity/session/revoke", new EmptyRequest(), toRevoke,
                _ => ClearLocalSession(), failed =>
                { if (failed.Status == 401 || failed.Status == 403) ClearLocalSession(); else Failure("退出失败，尚未撤销服务端 Token，请联网后重试。"); });
        }

        private void ClearLocalSession()
        {
            bool cleared = sessionCache == null || sessionCache.Clear();
            token = null; identity = null; RestoredFromCache = false; busy = false;
            context.Session.SignOut();
            if (loadedWorldScene.IsValid() && loadedWorldScene.isLoaded) SceneManager.UnloadSceneAsync(loadedWorldScene);
            loadedWorldScene = default; worldScene = null;
            SetOnlineError(cleared ? "已退出登录并清除本机缓存。" : "已撤销会话；本机缓存删除失败，请检查目录权限。");
            AppendOnline("身份会话已结束。");
            RefreshUi();
        }

        private static string NormalizePhoneInput(string value)
        {
            var phoneNumber = value.Trim().Replace(" ", "").Replace("-", "");
            return System.Text.RegularExpressions.Regex.IsMatch(phoneNumber, "^1[3-9][0-9]{9}$") ? "+86" + phoneNumber : phoneNumber;
        }

        private void EnterWorld()
        {
            if (busy || identity == null || context.Session.Phase != SessionPhase.Lobby) return;
            busy = true; worldLoading = true; LastError = null; SetOnlineError("正在连接大厅并请求世界路由...");
            var request = new RouteRequest { playerId = identity.playerId, homeRealmId = identity.homeRealmId,
                preferredClusterId = context.Configuration.backendWorldClusterId, preferredSceneId = context.Configuration.backendSceneId };
            JoinWorld(request);
        }

        private void JoinWorld(RouteRequest request)
        {
            client.Post<WorldRouteResponse>(context.Configuration.lobbyUrl, "v1/world/join", request, token,
                route => StartCoroutine(LoadWorld(route)), Failure);
        }

        private IEnumerator LoadWorld(WorldRouteResponse route)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(LoadWorldSteps(route));
            try
            {
                while (stack.Count > 0)
                {
                    var routine = stack.Peek();
                    object current = null; bool moved = false; Exception failure = null;
                    try { moved = routine.MoveNext(); if (moved) current = routine.Current; }
                    catch (Exception exception) { failure = exception; }
                    if (failure != null) { Failure("世界资源加载失败，请重试或重启客户端。"); yield break; }
                    if (!moved) { (stack.Pop() as IDisposable)?.Dispose(); continue; }
                    if (current is IEnumerator nested && !(current is AsyncOperationBase) &&
                        !(current is HandleBase) && !(current is CustomYieldInstruction))
                        stack.Push(nested);
                    else yield return current;
                }
            }
            finally
            {
                while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose();
                busy = false; worldLoading = false;
                RefreshUi();
            }
        }

        private IEnumerator LoadWorldSteps(WorldRouteResponse route)
        {
            var world = new WorldRoute { HomeRealmId = route.homeRealmId, WorldClusterId = route.worldClusterId,
                InstanceId = route.instanceId, SceneId = route.sceneId, Epoch = route.epoch };
            world.Validate();
            if (world.HomeRealmId != identity.homeRealmId) throw new InvalidOperationException("Route home realm mismatch.");
            yield return context.Resources.PrepareContentPackage("WorldCommon");
            worldScene = context.Resources.LoadScene("WorldCommon", context.Configuration.worldSceneAddress);
            yield return worldScene;
            if (worldScene.Status != EOperationStatus.Succeeded) throw new InvalidOperationException(worldScene.Error);
            loadedWorldScene = worldScene.SceneObject;
            if (worldScene.SceneObject.IsValid()) SceneManager.SetActiveScene(worldScene.SceneObject);
            context.Session.EnterWorld(world);
            AppendOnline("世界路由已由服务器确认：" + route.instanceId + " / " + route.sceneId + "。");
            AppendOnline("当前版本的剧情与角色读模型尚未接入在线服务；本机故事和战斗不会作为替代。");
        }

        private void Failure(string message)
        {
            busy = false; worldLoading = false; LastError = message;
            SetOnlineError("在线请求失败：" + message);
            AppendOnline("在线操作未完成。连接状态保持失败；请检查地址或重试。");
            RefreshUi();
        }

        private void Failure(BackendRequestError failure) => Failure(failure.Message);

        private void SetOnlineError(string message)
        {
            if (!context.Configuration.localSmokeMode && !string.IsNullOrWhiteSpace(message))
                AppendOnline(message);
        }

        private void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var events = new GameObject("InsectSpace UI EventSystem");
            ownedEvents = events; events.transform.SetParent(transform, false);
            events.AddComponent<EventSystem>();
            events.AddComponent<StandaloneInputModule>();
        }

        private void OnDestroy()
        {
            token = null;
            if (ownedEvents != null) Destroy(ownedEvents);
            if (loadedWorldScene.IsValid() && loadedWorldScene.isLoaded) SceneManager.UnloadSceneAsync(loadedWorldScene);
            if (uiFont != null) Destroy(uiFont);
        }

        private static void Stretch(RectTransform rect, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = min; rect.anchorMax = max; rect.offsetMin = offsetMin; rect.offsetMax = offsetMax;
        }

        private static void Place(RectTransform rect, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            Stretch(rect, min, max, offsetMin, offsetMax);
        }

        private Text Label(Transform parent, string value, int size, TextAnchor anchor)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>();
            ConfigureText(text, size, anchor);
            text.text = value;
            return text;
        }

        private void ConfigureText(Text text, int size, TextAnchor anchor)
        {
            text.font = uiFont != null ? uiFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size;
            text.alignment = anchor;
            text.color = new Color(0.88f, 0.9f, 0.86f, 1f);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.supportRichText = false;
        }

        private InputField Input(Transform parent, string placeholder, int size)
        {
            var go = Panel(parent, "Input", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                new Color(0.15f, 0.17f, 0.16f, 1f));
            var field = go.AddComponent<InputField>();
            var text = Label(go.transform, "", size, TextAnchor.MiddleLeft);
            Stretch(text.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 3f), new Vector2(-12f, -3f));
            text.color = new Color(0.95f, 0.92f, 0.82f, 1f);
            field.textComponent = text;
            var hint = Label(go.transform, placeholder, size - 2, TextAnchor.MiddleLeft);
            Stretch(hint.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 3f), new Vector2(-12f, -3f));
            hint.color = new Color(0.55f, 0.59f, 0.55f, 1f);
            field.placeholder = hint;
            return field;
        }

        private Button Button(Transform parent, string value, int size, UnityEngine.Events.UnityAction click)
        {
            var go = Panel(parent, value, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                new Color(0.22f, 0.31f, 0.27f, 1f));
            var button = go.AddComponent<Button>();
            var label = Label(go.transform, value, size, TextAnchor.MiddleCenter);
            Stretch(label.rectTransform, Vector2.zero, Vector2.one, new Vector2(8f, 3f), new Vector2(-8f, -3f));
            label.color = new Color(0.94f, 0.9f, 0.77f, 1f);
            button.targetGraphic = go.GetComponent<Image>();
            button.onClick.AddListener(click);
            return button;
        }

        private static void SetButtonFontSize(Button button, int size)
        {
            button.GetComponentInChildren<Text>(true).fontSize = size;
        }

        private static GameObject Panel(Transform parent, string name, Vector2 min, Vector2 max,
            Vector2 offsetMin, Vector2 offsetMax, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            Stretch(rect, min, max, offsetMin, offsetMax);
            go.GetComponent<Image>().color = color;
            return go;
        }
    }
}
