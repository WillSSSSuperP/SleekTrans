using System.IO;
using System.Text;

namespace SleekTrans;

/// <summary>
/// Deterministic en→zh term table for short labels ("NVIDIA App" -> 英伟达 应用).
/// A 1.5B model asked to "must output Chinese" hallucinates (网易云音乐), so labels are
/// forced through this table instead: no model, no invention, no latency.
/// Unknown words are kept as-is.
/// </summary>
internal static class TermDictionary
{
    private static Dictionary<string, string>? _table;

    private static readonly (string En, string Zh)[] BuiltIn =
    {
        // brands / products
        ("nvidia", "英伟达"), ("geforce", "英伟达显卡"), ("amd", "超威"), ("radeon", "镭龙"),
        ("intel", "英特尔"), ("microsoft", "微软"), ("windows", "视窗"), ("google", "谷歌"),
        ("apple", "苹果"), ("android", "安卓"), ("steam", "蒸汽平台"), ("epic", "史诗"),
        ("app", "应用"), ("studio", "工作室"), ("chrome", "浏览器"), ("edge", "浏览器"),
        ("discord", "迪斯科"), ("spotify", "声田"), ("photoshop", "修图工具"), ("office", "办公套件"),
        ("player", "播放器"), ("reader", "阅读器"), ("launcher", "启动器"), ("manager", "管理器"),
        ("driver", "驱动"), ("update", "更新"), ("setup", "安装程序"), ("installer", "安装程序"),
        ("tool", "工具"), ("client", "客户端"), ("server", "服务器"), ("beta", "测试版"),
        ("pro", "专业版"), ("plus", "增强版"), ("lite", "精简版"), ("mobile", "移动版"),
        ("cloud", "云"), ("online", "在线"), ("offline", "离线"), ("web", "网页"),
        ("store", "商店"), ("shop", "商店"), ("library", "库"), ("market", "市场"),
        ("community", "社区"), ("profile", "个人资料"), ("account", "账号"), ("login", "登录"),
        ("sign in", "登录"), ("sign up", "注册"), ("logout", "退出登录"), ("password", "密码"),
        ("settings", "设置"), ("options", "选项"), ("preferences", "首选项"), ("config", "配置"),
        ("help", "帮助"), ("about", "关于"), ("exit", "退出"), ("quit", "退出"),
        ("close", "关闭"), ("back", "返回"), ("next", "下一步"), ("continue", "继续"),
        ("cancel", "取消"), ("confirm", "确认"), ("apply", "应用"), ("reset", "重置"),
        ("start", "开始"), ("stop", "停止"), ("pause", "暂停"), ("resume", "继续"),
        ("play", "开始游戏"), ("pause menu", "暂停菜单"), ("main menu", "主菜单"),
        ("new game", "新游戏"), ("load game", "读取存档"), ("save game", "保存游戏"),
        ("save", "存档"), ("load", "读取"), ("checkpoint", "检查点"), ("autosave", "自动存档"),
        ("download", "下载"), ("upload", "上传"), ("install", "安装"), ("uninstall", "卸载"),
        ("edit", "编辑"), ("delete", "删除"), ("search", "搜索"), ("filter", "筛选"),
        ("sort", "排序"), ("refresh", "刷新"), ("retry", "重试"), ("skip", "跳过"),
        ("free", "免费"), ("demo", "试玩"), ("trial", "试用"), ("purchase", "购买"),
        ("buy", "购买"), ("cart", "购物车"), ("wishlist", "愿望单"), ("gift", "礼物"),
        ("version", "版本"), ("language", "语言"), ("audio", "音频"), ("video", "画面"),
        ("graphics", "画面"), ("controls", "操作"), ("keyboard", "键盘"), ("mouse", "鼠标"),
        ("gamepad", "手柄"), ("controller", "手柄"), ("volume", "音量"), ("brightness", "亮度"),
        ("resolution", "分辨率"), ("windowed", "窗口化"), ("fullscreen", "全屏"), ("vsync", "垂直同步"),
        ("fps", "帧率"), ("quality", "画质"), ("low", "低"), ("medium", "中"), ("high", "高"),
        ("ultra", "极高"), ("custom", "自定义"), ("easy", "简单"), ("normal", "普通"), ("hard", "困难"),
        ("difficulty", "难度"), ("tutorial", "教程"), ("achievement", "成就"), ("achievements", "成就"),
        ("inventory", "背包"), ("map", "地图"), ("quest", "任务"), ("quests", "任务"),
        ("skill", "技能"), ("skills", "技能"), ("level", "等级"), ("experience", "经验"),
        ("health", "生命"), ("mana", "魔力"), ("stamina", "体力"), ("attack", "攻击"),
        ("defense", "防御"), ("speed", "速度"), ("item", "物品"), ("items", "物品"),
        ("weapon", "武器"), ("armor", "护甲"), ("potion", "药水"), ("gold", "金币"),
        ("coins", "金币"), ("boss", "首领"), ("enemy", "敌人"), ("enemies", "敌人"),
        ("ally", "盟友"), ("party", "队伍"), ("guild", "公会"), ("chat", "聊天"),
        ("friends", "好友"), ("friend", "好友"), ("invite", "邀请"), ("join", "加入"),
        ("leave", "离开"), ("ready", "准备就绪"), ("waiting", "等待中"), ("loading", "加载中"),

        // words the dictionary glosses badly, plus frequent UI phrases
        ("game", "游戏"), ("screen", "屏幕"), ("full screen", "全屏"), ("full", "完整"),
        ("new", "新"), ("traveler", "旅人"), ("traveler's", "旅人的"),
        ("save game", "保存进度"), ("load game", "读取进度"), ("new game", "新游戏"),
        ("main menu", "主菜单"), ("pause menu", "暂停菜单"), ("game menu", "游戏菜单"),
        ("settings menu", "设置菜单"), ("start game", "开始游戏"), ("quit game", "退出游戏"),

        // common words, so compound labels can be translated piece by piece
        ("block", "方块"), ("bench", "工作台"), ("craft", "工艺"), ("plain", "朴素"),
        ("stone", "石头"), ("wood", "木头"), ("wooden", "木制"), ("iron", "铁"), ("steel", "钢"),
        ("gold", "金"), ("golden", "金色"), ("silver", "银"), ("copper", "铜"), ("crystal", "水晶"),
        ("water", "水"), ("fire", "火"), ("earth", "大地"), ("wind", "风"), ("ice", "冰"),
        ("dark", "黑暗"), ("light", "光"), ("night", "夜晚"), ("day", "白天"), ("moon", "月亮"),
        ("sun", "太阳"), ("star", "星星"), ("sky", "天空"), ("sea", "海洋"), ("forest", "森林"),
        ("cave", "洞穴"), ("dungeon", "地牢"), ("castle", "城堡"), ("tower", "塔"), ("village", "村庄"),
        ("town", "城镇"), ("city", "城市"), ("road", "道路"), ("bridge", "桥"), ("gate", "大门"),
        ("door", "门"), ("key", "钥匙"), ("lock", "锁"), ("chest", "箱子"), ("box", "盒子"),
        ("bag", "包"), ("book", "书"), ("scroll", "卷轴"), ("gem", "宝石"), ("ore", "矿石"),
        ("pickaxe", "镐"), ("axe", "斧头"), ("hammer", "锤子"), ("bow", "弓"), ("arrow", "箭"),
        ("shield", "盾牌"), ("sword", "剑"), ("blade", "刀刃"), ("armour", "护甲"),
        ("king", "国王"), ("queen", "女王"), ("knight", "骑士"), ("mage", "法师"), ("wizard", "巫师"),
        ("warrior", "战士"), ("hunter", "猎人"), ("rogue", "盗贼"), ("priest", "牧师"), ("healer", "治疗者"),
        ("magic", "魔法"), ("spell", "法术"), ("rune", "符文"), ("soul", "灵魂"), ("life", "生命"),
        ("death", "死亡"), ("blood", "血"), ("bone", "骨头"), ("flesh", "血肉"), ("demon", "恶魔"),
        ("dragon", "巨龙"), ("beast", "野兽"), ("monster", "怪物"), ("ghost", "幽灵"), ("spirit", "精灵"),
        ("crafting", "制作"), ("mining", "挖矿"), ("farming", "耕种"), ("building", "建造"),
        ("survival", "生存"), ("creative", "创造"), ("adventure", "冒险"), ("story", "故事"),
        ("world", "世界"), ("island", "岛屿"), ("mountain", "山"), ("river", "河流"), ("lake", "湖泊"),
        ("desert", "沙漠"), ("swamp", "沼泽"), ("snow", "雪"), ("rain", "雨"), ("storm", "风暴"),
        ("north", "北"), ("south", "南"), ("east", "东"), ("west", "西"), ("center", "中心"),
        ("small", "小"), ("big", "大"), ("large", "大型"), ("tiny", "微型"), ("mini", "迷你"),
        ("new", "新"), ("old", "旧"), ("ancient", "远古"), ("epic", "史诗"), ("legend", "传说"),
        ("legendary", "传奇"), ("rare", "稀有"), ("common", "普通"), ("unique", "独特"),
        ("fast", "快速"), ("slow", "缓慢"), ("strong", "强力"), ("weak", "虚弱"),
        ("one", "一"), ("two", "二"), ("three", "三"), ("four", "四"), ("five", "五"),
        ("first", "第一"), ("second", "第二"), ("third", "第三"),
        ("launch", "启动"), ("run", "运行"), ("open", "打开"), ("menu", "菜单"), ("list", "列表"),
        ("info", "信息"), ("name", "名称"), ("type", "类型"), ("size", "大小"), ("time", "时间"),
        ("date", "日期"), ("file", "文件"), ("folder", "文件夹"), ("path", "路径"), ("data", "数据"),
        ("user", "用户"), ("admin", "管理员"), ("system", "系统"), ("network", "网络"),
        ("connection", "连接"), ("error", "错误"), ("warning", "警告"), ("success", "成功"),
        ("failed", "失败"), ("complete", "完成"), ("progress", "进度"), ("status", "状态"),

        // 游戏标题（逐词硬拼会出"欧元 卡车 模拟器"这种），整句优先
        ("euro truck simulator", "欧洲卡车模拟"), ("american truck simulator", "美国卡车模拟"),
        ("truck simulator", "卡车模拟"), ("euro truck", "欧洲卡车"),
        ("flight simulator", "飞行模拟"), ("train simulator", "火车模拟"),
        ("city simulator", "城市模拟"), ("farm simulator", "农场模拟"),
    };

    public static Dictionary<string, string> Table => _table ??= Build();

    private static Dictionary<string, string> Build()
    {
        var table = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (en, zh) in BuiltIn) table[en] = zh;

        // optional user overrides: %APPDATA%\SleekTrans\terms.tsv  (english<TAB>chinese)
        try
        {
            var file = Path.Combine(Config.Dir, "terms.tsv");
            if (File.Exists(file))
            {
                foreach (var line in File.ReadAllLines(file, Encoding.UTF8))
                {
                    if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#')) continue;
                    var parts = line.Split('\t');
                    if (parts.Length >= 2) table[parts[0].Trim()] = parts[1].Trim();
                }
            }
        }
        catch
        {
            // overrides are optional
        }

        return table;
    }

    /// <summary>
    /// Forces a label into Chinese using the table, splitting compound words
    /// (blockbench -> block + bench -> 方块工作台). Unknown fragments stay as they are.
    /// </summary>
    public static (string Text, bool AnyMapped) TranslateLabel(string text)
    {
        // whole-label entries first ("full screen", "new game")
        var trimmed = text.Trim();
        if (Table.TryGetValue(trimmed, out var whole))
            return (whole, true);

        // "Euro Truck Simulator 2"：把结尾的编号拆出来，剩下的整句命中后再拼回去
        var (body, tail) = SplitTrailingNumber(trimmed);
        if (tail.Length > 0 && Table.TryGetValue(body, out var wholeBody))
            return (wholeBody + " " + tail, true);

        var sb = new StringBuilder();
        bool mapped = false;

        foreach (var raw in text.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var word = raw.Trim('.', ',', ':', ';', '!', '?', '"', '\'', '(', ')', '[', ']', '-', '_', '·', '+', '#', '*');
            word = word.TrimEnd('+', '#', '*', '.', '-');
            if (word.Length == 0)
            {
                sb.Append(raw).Append(' ');
                continue;
            }

            var zh = TranslateWord(word, out bool hit);
            mapped |= hit;

            // 中文之间不要空格："欧元 卡车 模拟器" -> "欧元卡车模拟器"
            if (sb.Length > 0 && !EndsWithSpace(sb) && !StartsWithLatin(zh) && !LastIsLatin(sb))
                sb.Append(zh);
            else
                sb.Append(zh).Append(' ');
        }

        return (sb.ToString().Trim(), mapped);
    }

    /// <summary>
    /// Guarantees Chinese output for a label: dictionary first, phonetic transliteration for
    /// anything the dictionary doesn't know. Never returns plain English.
    /// </summary>
    public static string ForceChinese(string text)
    {
        var parts = text.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        var output = new List<string>();

        foreach (var part in parts)
        {
            if (part.Any(c => c is >= '\u4E00' and <= '\u9FFF') || part.All(char.IsDigit))
            {
                output.Add(part);
                continue;
            }

            var (zh, mapped) = TranslateLabel(part);
            output.Add(mapped ? zh : Transliterator.FromLatin(part));
        }

        var result = string.Join(' ', output).Trim();
        return string.IsNullOrWhiteSpace(result) ? text : result;
    }

    private static string TranslateWord(string word, out bool mapped)
    {
        mapped = false;
        if (Table.TryGetValue(word, out var direct))
        {
            mapped = true;
            return direct;
        }

        // built-in table first (curated senses beat dictionary first-senses)
        var builtInSegment = SegmentWith(Table, word);
        if (builtInSegment is not null)
        {
            mapped = true;
            return builtInSegment;
        }

        // the big shipped dictionary (real dictionary glosses)
        if (WordDictionary.TryGet(word, out var gloss))
        {
            mapped = true;
            return NormalizeGloss(gloss);
        }

        var bigSegment = WordDictionary.Segment(word);
        if (bigSegment is not null)
        {
            mapped = true;
            return bigSegment;
        }

        // longest-match segmentation: "blockbench" -> block + bench
        var pieces = new List<string>();
        int i = 0;
        while (i < word.Length)
        {
            int take = 0;
            string? found = null;

            for (int len = Math.Min(word.Length - i, 18); len >= 3; len--)
            {
                var slice = word.Substring(i, len);
                if (Table.TryGetValue(slice, out var zh))
                {
                    take = len;
                    found = zh;
                    break;
                }
            }

            if (found is null)
            {
                // OCR noise rescue: one wrong letter still matches a known word
                // ("NMIDIA" -> nvidia -> 英伟达)
                var fuzzy = FuzzyLookup(word);
                if (fuzzy is not null && pieces.Count == 0)
                {
                    mapped = true;
                    return fuzzy;
                }

                return word; // not segmentable, leave untouched
            }

            pieces.Add(found);
            i += take;
        }

        if (pieces.Count == 0) return word;

        mapped = true;
        return string.Concat(pieces);
    }

    /// <summary>Matches a word that differs from a known term by exactly one letter.</summary>
    private static string? FuzzyLookup(string word)
    {
        if (word.Length < 5) return null;

        foreach (var (key, value) in Table)
        {
            if (key.Length != word.Length || key.Contains(' ')) continue;
            if (IsOneEditApart(key, word)) return value;
        }

        return null;
    }

    /// <summary>Longest-match segmentation against an arbitrary table (used for the curated one).</summary>
    private static string? SegmentWith(Dictionary<string, string> table, string word)
    {
        if (word.Length < 6) return null;

        var pieces = new List<string>();
        int i = 0;

        while (i < word.Length)
        {
            int take = 0;
            string? found = null;

            for (int len = Math.Min(word.Length - i, 20); len >= 4; len--)
            {
                if (table.TryGetValue(word.Substring(i, len), out var zh))
                {
                    take = len;
                    found = zh;
                    break;
                }
            }

            if (found is null) return null;

            pieces.Add(found);
            i += take;
        }

        return pieces.Count > 0 ? string.Concat(pieces) : null;
    }


    /// <summary>"Euro Truck Simulator 2" -> ("Euro Truck Simulator", "2")</summary>
    private static (string Body, string Tail) SplitTrailingNumber(string text)
    {
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return (text, "");

        var last = parts[^1];
        bool isNumber = last.All(char.IsDigit)
                        || last.Equals("II", StringComparison.OrdinalIgnoreCase)
                        || last.Equals("III", StringComparison.OrdinalIgnoreCase)
                        || last.Equals("IV", StringComparison.OrdinalIgnoreCase)
                        || last.Equals("V", StringComparison.OrdinalIgnoreCase);

        return isNumber ? (string.Join(' ', parts[..^1]), last) : (text, "");
    }

    private static bool EndsWithSpace(StringBuilder sb) => sb.Length > 0 && sb[^1] == ' ';

    private static bool LastIsLatin(StringBuilder sb)
        => sb.Length > 0 && ((sb[^1] >= 'A' && sb[^1] <= 'Z') || (sb[^1] >= 'a' && sb[^1] <= 'z') || char.IsDigit(sb[^1]));

    private static bool StartsWithLatin(string s)
        => s.Length > 0 && ((s[0] >= 'A' && s[0] <= 'Z') || (s[0] >= 'a' && s[0] <= 'z') || char.IsDigit(s[0]));

    /// <summary>"n. 块；街区" -> "块"；"[计] 应用" -> "应用"</summary>
    private static string NormalizeGloss(string gloss)
    {
        var s = gloss.Trim();

        // drop leading domain tags like [计] [医] [网络] [人名]
        while (s.StartsWith('['))
        {
            int end = s.IndexOf(']');
            if (end <= 0) break;
            s = s[(end + 1)..].Trim();
        }

        // 去掉中文括号里的解释：欧元（欧盟的统一货币单位） -> 欧元
        foreach (var open in new[] { '（', '(' })
        {
            int paren = s.IndexOf(open);
            if (paren > 0) s = s[..paren].Trim();
        }

        s = s.TrimStart('n', 'v', 'a', 'd', 'p', 'c', 'i', 't', 'r', 'e', 'o', 'j', 'b', '.', ' ');
        s = s.Trim();

        foreach (var sep in new[] { '；', ';', '，', ',', '、' })
        {
            int idx = s.IndexOf(sep);
            if (idx > 0) s = s[..idx];
        }

        s = s.Trim().Trim('…', '.', '。');
        if (s.Length > 12) s = s[..12];
        return string.IsNullOrWhiteSpace(s) ? gloss.Trim() : s;
    }

    private static bool IsOneEditApart(string a, string b)
    {
        int diff = 0;
        for (int i = 0; i < a.Length; i++)
        {
            if (char.ToLowerInvariant(a[i]) == char.ToLowerInvariant(b[i])) continue;
            if (++diff > 1) return false;
        }
        return diff == 1;
    }
}
