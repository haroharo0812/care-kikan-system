using CareErp.Core.Meta;
using CareErp.Core.Services;
using Microsoft.Data.SqlClient;

namespace CareErp.Core.Data;

/// <summary>
/// 動作確認用のサンプルデータ(架空)。世田谷区に5事業所を持つ法人を想定し、
/// ダッシュボードの各種警告が出るように一部の期限切れ・未実施を意図的に混ぜる。
/// </summary>
public static class SampleData
{
    private static readonly string[] Family = ["佐藤", "鈴木", "高橋", "田中", "伊藤", "渡辺", "山本", "中村", "小林", "加藤", "吉田", "山田", "佐々木", "山口", "松本", "井上", "木村", "林", "斎藤", "清水"];
    private static readonly string[] FamilyKana = ["サトウ", "スズキ", "タカハシ", "タナカ", "イトウ", "ワタナベ", "ヤマモト", "ナカムラ", "コバヤシ", "カトウ", "ヨシダ", "ヤマダ", "ササキ", "ヤマグチ", "マツモト", "イノウエ", "キムラ", "ハヤシ", "サイトウ", "シミズ"];
    private static readonly string[] Female = ["ハナ", "トメ", "キヨ", "フミ", "ミツ", "シズ", "ヨシ", "チヨ", "ハル", "ユキ"];
    private static readonly string[] FemaleKanji = ["ハナ", "トメ", "キヨ", "フミ", "ミツ", "静子", "芳子", "千代", "春子", "幸子"];
    private static readonly string[] Male = ["シゲル", "イサム", "マサオ", "キヨシ", "ヒロシ", "タケシ", "ススム", "マモル", "アキラ", "ミノル"];
    private static readonly string[] MaleKanji = ["茂", "勇", "正雄", "清", "博", "武", "進", "守", "明", "実"];

    public static void Load(Db db, DateTime today)
    {
        var rnd = new Random(20261005);
        db.InTransaction((con, tx) =>
        {
            object? Ins(string sql, params (string, object?)[] ps)
            {
                using var cmd = Db.Command(con, tx, sql, Db.P(ps));
                return cmd.ExecuteScalar();
            }

            /* ---------- 事業所 ---------- */
            var o = new Dictionary<string, int>();
            void Office(string key, string no, string name, string type, string muni, int? cap, DateTime designated, string manager)
                => o[key] = Convert.ToInt32(Ins("""
                    INSERT INTO dbo.M_Office (OfficeNo, Name, ServiceTypeCode, Municipality, AreaGrade, TreatmentGrade, Capacity, DesignationDate, DesignationExpiry, Address, Phone, ManagerName)
                    OUTPUT INSERTED.OfficeId VALUES (@no, @n, @t, @m, 1, @tg, @c, @d, @e, N'東京都世田谷区桜一丁目1番1号', '03-0000-0000', @mg)
                    """, ("no", no), ("n", name), ("t", type), ("m", muni), ("tg", type == "43" ? "一律" : type == "51" ? "Ⅰロ" : "Ⅰイ"), ("c", cap), ("d", designated),
                    ("e", Validators.DesignationExpiry(designated)), ("mg", manager)));
            Office("hv", "1370100011", "ケアステーションさくら", "11", "東京都", null, today.AddYears(-6).AddMonths(4), "佐藤 恵子");
            Office("dc", "1370100029", "デイサービスさくら", "15", "東京都", 30, today.AddYears(-3), "高橋 誠");
            Office("cm", "1370100037", "さくら居宅介護支援センター", "43", "世田谷区", null, today.AddYears(-2), "田中 由美");
            Office("sp", "1370100045", "特別養護老人ホームさくらの杜", "51", "東京都", 60, today.AddYears(-4), "伊藤 健一");
            Office("gh", "1390100015", "グループホームさくら", "32", "世田谷区", 18, today.AddYears(-1), "渡辺 直子");

            /* ---------- 職員 ---------- */
            var staff = new Dictionary<string, List<(int Id, string Role, string Emp)>>();
            var code = 0;
            int Staff(string office, string name, string kana, string role, string emp, string? qual, bool dem = false,
                      string? login = null, string appRole = Roles.Staff, DateTime? cmExpiry = null)
            {
                code++;
                var id = Convert.ToInt32(Ins("""
                    INSERT INTO dbo.M_Staff (StaffCode, Name, Kana, OfficeId, JobRole, EmploymentType, Qualification, DementiaBasicTraining,
                        CareManagerNo, CareManagerExpiry, HireDate, LoginId, PasswordHash, AppRole)
                    OUTPUT INSERTED.StaffId VALUES (@c, @n, @k, @o, @r, @e, @q, @d, @cmn, @cme, @h, @l, @p, @a)
                    """, ("c", $"S{code:0000}"), ("n", name), ("k", kana), ("o", o[office]), ("r", role), ("e", emp), ("q", qual), ("d", dem),
                    ("cmn", cmExpiry == null ? null : $"1300{code:000000}"), ("cme", cmExpiry), ("h", today.AddYears(-3).AddDays(-code * 17)),
                    ("l", login), ("p", login == null ? null : PasswordHasher.Hash(login == "admin" ? "Admin1234" : "Pass1234")), ("a", appRole)));
                if (!staff.TryGetValue(office, out var l)) staff[office] = l = [];
                l.Add((id, role, emp));
                return id;
            }

            Staff("cm", "システム管理者", "システムカンリシャ", "事務員", "常勤専従", null, login: "admin", appRole: Roles.Admin);
            Staff("hv", "佐藤 恵子", "サトウ ケイコ", "サービス提供責任者", "常勤兼務", "介護福祉士", login: "manager", appRole: Roles.Manager);
            Staff("hv", "加藤 美咲", "カトウ ミサキ", "介護職員", "常勤専従", "介護福祉士", login: "staff", appRole: Roles.Staff);
            Staff("hv", "吉田 恭子", "ヨシダ キョウコ", "介護職員", "常勤専従", "実務者研修");
            Staff("hv", "山田 和子", "ヤマダ カズコ", "介護職員", "非常勤", "初任者研修");
            Staff("hv", "佐々木 洋子", "ササキ ヨウコ", "介護職員", "非常勤", "初任者研修");
            Staff("dc", "高橋 誠", "タカハシ マコト", "管理者", "常勤兼務", "社会福祉士");
            Staff("dc", "山口 達也", "ヤマグチ タツヤ", "生活相談員", "常勤専従", "社会福祉士");
            Staff("dc", "松本 由紀", "マツモト ユキ", "看護職員", "非常勤", "看護師");
            Staff("dc", "井上 大輔", "イノウエ ダイスケ", "介護職員", "常勤専従", "介護福祉士");
            Staff("dc", "木村 翔", "キムラ ショウ", "介護職員", "常勤専従", null);   // 無資格・認知症介護基礎研修未受講(警告対象)
            Staff("dc", "林 真理", "ハヤシ マリ", "機能訓練指導員", "非常勤", "理学療法士");
            Staff("cm", "田中 由美", "タナカ ユミ", "介護支援専門員", "常勤兼務", "介護福祉士, 主任介護支援専門員", cmExpiry: today.AddYears(2));
            Staff("cm", "斎藤 浩二", "サイトウ コウジ", "介護支援専門員", "常勤専従", "社会福祉士", cmExpiry: today.AddMonths(4));  // 更新期限が近い
            Staff("cm", "事務 花子", "ジム ハナコ", "事務員", "常勤専従", null, login: "clerk", appRole: Roles.Clerk);
            Staff("sp", "伊藤 健一", "イトウ ケンイチ", "管理者", "常勤専従", "社会福祉士");
            Staff("sp", "清水 綾", "シミズ アヤ", "生活相談員", "常勤専従", "社会福祉士");
            Staff("sp", "中村 智子", "ナカムラ トモコ", "介護支援専門員", "常勤兼務", "介護福祉士", cmExpiry: today.AddYears(3));
            for (var i = 0; i < 3; i++) Staff("sp", $"看護 {i + 1}郎", $"カンゴ {i + 1}", "看護職員", "常勤専従", "看護師");
            for (var i = 0; i < 18; i++) Staff("sp", $"{Family[i % 20]} 介{i + 1}", $"{FamilyKana[i % 20]} カイ", "介護職員", i < 15 ? "常勤専従" : "非常勤", i % 4 == 0 ? "初任者研修" : "介護福祉士");
            Staff("gh", "渡辺 直子", "ワタナベ ナオコ", "管理者", "常勤兼務", "介護福祉士");
            Staff("gh", "小林 さやか", "コバヤシ サヤカ", "計画作成担当者", "常勤兼務", "介護支援専門員", cmExpiry: today.AddYears(1));
            for (var i = 0; i < 6; i++) Staff("gh", $"{Family[(i + 5) % 20]} 支{i + 1}", $"{FamilyKana[(i + 5) % 20]} シ", "介護職員", i < 5 ? "常勤専従" : "非常勤", "初任者研修", dem: true);

            /* ---------- 利用者 ---------- */
            var levels = new[] { "要介護1", "要介護2", "要介護3", "要介護4", "要介護5" };
            var clients = new List<(int Id, string Level, string Group, DateTime CertStart, DateTime CertEnd, string Name)>();
            for (var i = 0; i < 40; i++)
            {
                var group = i < 24 ? "home" : i < 34 ? "sp" : "gh";
                var female = i % 3 != 0;
                var fi = i % 20;
                var gi = (i * 7) % 10;
                var name = $"{Family[fi]} {(female ? FemaleKanji[gi] : MaleKanji[gi])}";
                var kana = $"{FamilyKana[fi]} {(female ? Female[gi] : Male[gi])}";
                var level = group switch
                {
                    "sp" => levels[2 + i % 3],
                    "gh" => levels[i % 4],
                    _ => levels[i % 5],
                };
                var birth = today.AddYears(-(72 + i % 22)).AddDays(-rnd.Next(0, 365));
                var certStart = new DateTime(today.Year, today.Month, 1).AddMonths(-rnd.Next(3, 20));
                var certEnd = certStart.AddMonths(i % 4 == 0 ? 24 : 36).AddDays(-1);
                if (i == 3) certEnd = today.AddDays(25);            // 更新間近
                if (i == 27) certEnd = today.AddDays(50);
                var copay = i % 9 == 0 ? 2 : i % 13 == 0 ? 3 : 1;
                var id = Convert.ToInt32(Ins("""
                    INSERT INTO dbo.T_Client (ClientCode, Name, Kana, BirthDate, Gender, Address, Phone, InsurerNo, InsuredNo, CareLevel, CertStart, CertEnd,
                        CopayRate, CopayCertEnd, CareManagerOffice, CareManagerName, EmergencyContact, Status, StartDate)
                    OUTPUT INSERTED.ClientId VALUES (@c, @n, @k, @b, @g, @a, @p, '131128', @ins, @l, @cs, @ce, @cp, @cpe, @cmo, @cmn, @ec, N'利用中', @sd)
                    """, ("c", $"C{i + 1:0000}"), ("n", name), ("k", kana), ("b", birth), ("g", female ? "女" : "男"),
                    ("a", $"東京都世田谷区桜{i % 3 + 1}丁目{i + 2}番"), ("p", $"03-1111-{1000 + i}"), ("ins", $"{1000000001 + i * 13}"), ("l", level),
                    ("cs", certStart), ("ce", certEnd), ("cp", copay), ("cpe", Validators.CopayCertEnd(today)),
                    ("cmo", group == "home" ? "さくら居宅介護支援センター" : null), ("cmn", group == "home" ? (i % 2 == 0 ? "田中 由美" : "斎藤 浩二") : null),
                    ("ec", $"長男 {Family[fi]} 一郎 090-0000-{1000 + i}"), ("sd", certStart)));
                clients.Add((id, level, group, certStart, certEnd, name));
            }
            // 終了済み(保存期間経過)の利用者
            var ended = Ins("""
                INSERT INTO dbo.T_Client (ClientCode, Name, Kana, BirthDate, Gender, InsurerNo, InsuredNo, CareLevel, CertStart, CertEnd, CopayRate, Status, StartDate, EndDate)
                OUTPUT INSERTED.ClientId
                VALUES (N'C9001', N'元利用 太郎', N'モトリヨウ タロウ', '1930-04-01', N'男', '131128', '1000009001', N'要介護3', '2017-04-01', '2019-03-31', 1, N'終了', '2017-04-01', '2019-03-31')
                """);
            foreach (var off in new[] { "sp", "cm" })
                Ins("""
                    INSERT INTO dbo.T_Contract (ClientId, OfficeId, ImportantExplainedOn, ContractDate, SignedBy, Relation, PrivacyConsent, EndDate, EndReason)
                    VALUES (@c, @o, '2017-04-01', '2017-04-01', N'元利用 一郎', N'長男', 1, '2019-03-31', N'死亡による契約終了')
                    """, ("c", ended), ("o", o[off]));

            /* ---------- 契約・計画 ---------- */
            var codes = new Dictionary<(string Type, string? Level, string Item), int>();
            using (var cmd = Db.Command(con, tx, "SELECT ServiceCodeId, ServiceTypeCode, CareLevel, ItemCode FROM dbo.M_ServiceCode", null))
            using (var rd = cmd.ExecuteReader())
                while (rd.Read()) codes[(rd.GetString(1), rd.IsDBNull(2) ? null : rd.GetString(2), rd.GetString(3))] = rd.GetInt32(0);
            int Code(string type, string? level, string? item = null)
                => codes.First(k => k.Key.Type == type && (level == null ? item == k.Key.Item : k.Key.Level == level)).Value;

            var pairs = new List<(int Client, string Office, string Level, DateTime Start, DateTime End, int Index)>();
            for (var i = 0; i < clients.Count; i++)
            {
                var c = clients[i];
                var offs = c.Group switch
                {
                    "home" => i % 3 == 0 ? new[] { "cm", "hv", "dc" } : i % 3 == 1 ? ["cm", "hv"] : ["cm", "dc"],
                    "sp" => ["sp"],
                    _ => new[] { "gh" },
                };
                foreach (var off in offs)
                {
                    pairs.Add((c.Id, off, c.Level, c.CertStart, c.CertEnd, i));
                    Ins("""
                        INSERT INTO dbo.T_Contract (ClientId, OfficeId, ImportantExplainedOn, ContractDate, SignedBy, Relation, PrivacyConsent)
                        VALUES (@c, @o, @d, @d, @s, N'長男', 1)
                        """, ("c", c.Id), ("o", o[off]), ("d", c.CertStart), ("s", $"{c.Name[..c.Name.IndexOf(' ')]} 一郎"));
                    var planType = off switch { "cm" => "居宅サービス計画", "hv" => "訪問介護計画", "dc" => "通所介護計画", "sp" => "施設サービス計画", _ => "認知症対応型共同生活介護計画" };
                    var pStart = c.CertStart;
                    var pEnd = i == 5 && off == "hv" ? today.AddDays(-3) : i == 8 ? today.AddDays(20) : c.CertEnd;
                    var draft = i == 11 && off == "dc";
                    Ins("""
                        INSERT INTO dbo.T_CarePlan (ClientId, OfficeId, PlanType, CreatedOn, PeriodStart, PeriodEnd, Needs, LongTermGoal, ShortTermGoal, ServiceContent,
                            MeetingOn, ExplainedOn, ConsentOn, DeliveredOn, Status)
                        VALUES (@c, @o, @t, @s, @s, @e, N'自宅での生活を続けたい。入浴が一人では難しい。', N'住み慣れた自宅で安全に暮らし続ける', N'週2回入浴し清潔を保つ',
                            N'身体介護(入浴・排泄)、通所での機能訓練', @s, @x, @x, @x, @st)
                        """, ("c", c.Id), ("o", o[off]), ("t", planType), ("s", pStart), ("e", pEnd),
                        ("x", draft ? null : pStart), ("st", draft ? "原案" : "確定"));
                }
            }

            /* ---------- サービス提供実績(前月・当月) ---------- */
            var monthStart = new DateTime(today.Year, today.Month, 1);
            var from = monthStart.AddMonths(-1);
            var sfMap = staff.ToDictionary(k => k.Key, v => v.Value.Where(s => s.Role is "介護職員" or "サービス提供責任者" or "介護支援専門員" or "計画作成担当者").Select(s => s.Id).ToList());
            void Rec(int client, string off, DateTime d, int scid, TimeSpan? st, TimeSpan? et, string content)
            {
                var staffList = sfMap[off];
                Ins("""
                    INSERT INTO dbo.T_ServiceRecord (ClientId, OfficeId, ServiceDate, StartTime, EndTime, ServiceCodeId, Quantity, StaffId, Temperature, BpHigh, BpLow, Content, CreatedBy)
                    VALUES (@c, @o, @d, @st, @et, @s, 1, @sf, @t, @bh, @bl, @ct, N'sample')
                    """, ("c", client), ("o", o[off]), ("d", d), ("st", st), ("et", et), ("s", scid), ("sf", staffList[rnd.Next(staffList.Count)]),
                    ("t", 36.0m + rnd.Next(0, 9) / 10m), ("bh", 115 + rnd.Next(0, 30)), ("bl", 65 + rnd.Next(0, 20)), ("ct", content));
            }
            for (var d = from; d < today; d = d.AddDays(1))
            {
                foreach (var p in pairs)
                {
                    if (d < p.Start || d > p.End) continue;
                    var dow = (int)d.DayOfWeek;
                    switch (p.Office)
                    {
                        case "cm":
                            if (d.Day == 1) Rec(p.Client, "cm", d, Code("43", p.Level), null, null, "給付管理・居宅サービス計画に基づく支援");
                            break;
                        case "hv":
                            // 要介護5 の一部利用者は毎日2回の身体介護で支給限度額を超える
                            if (p.Level == "要介護5" && p.Index % 10 == 4)
                            {
                                Rec(p.Client, "hv", d, Code("11", null, "1311"), new(9, 0, 0), new(10, 15, 0), "起床介助・排泄・更衣・朝食介助");
                                Rec(p.Client, "hv", d, Code("11", null, "1311"), new(17, 0, 0), new(18, 15, 0), "夕食介助・排泄・就寝準備");
                                Rec(p.Client, "hv", d, Code("11", null, "1211"), new(12, 0, 0), new(12, 45, 0), "昼食介助・服薬確認");
                            }
                            else if (dow is 1 or 3 or 5)
                                Rec(p.Client, "hv", d, Code("11", null, p.Index % 2 == 0 ? "1211" : "2211"), new(10, 0, 0), new(10, 45, 0),
                                    p.Index % 2 == 0 ? "入浴介助・排泄介助" : "掃除・調理・買い物");
                            break;
                        case "dc":
                            if (dow is 2 or 4)
                            {
                                Rec(p.Client, "dc", d, Code("15", p.Level), new(9, 15, 0), new(16, 30, 0), "送迎・機能訓練・昼食・レクリエーション");
                                Rec(p.Client, "dc", d, Code("15", null, "5301"), new(10, 30, 0), new(11, 0, 0), "入浴介助");
                            }
                            break;
                        case "sp":
                            Rec(p.Client, "sp", d, Code("51", p.Level), null, null, "日中は談話室で過ごす。食事全量摂取。");
                            break;
                        case "gh":
                            Rec(p.Client, "gh", d, Code("32", p.Level), null, null, "調理の手伝いに参加。夜間良眠。");
                            break;
                    }
                }
            }

            /* ---------- モニタリング(居宅介護支援) ---------- */
            var cmStaff = staff["cm"].Where(s => s.Role == "介護支援専門員").Select(s => s.Id).ToArray();
            foreach (var p in pairs.Where(p => p.Office == "cm"))
            {
                for (var m = 3; m >= 0; m--)
                {
                    var md = monthStart.AddMonths(-m).AddDays(14 + p.Index % 10);
                    if (md >= today || md < p.Start) continue;
                    if (m == 1 && p.Index == 7) continue;    // 前月のモニタリング漏れ(警告対象)
                    Ins("""
                        INSERT INTO dbo.T_Monitoring (ClientId, OfficeId, StaffId, MonitoredOn, Method, GoalStatus, Content, NeedsReview)
                        VALUES (@c, @o, @s, @d, @mt, N'短期目標はおおむね達成', N'サービス利用状況を確認。体調は安定している。', 0)
                        """, ("c", p.Client), ("o", o["cm"]), ("s", cmStaff[p.Index % cmStaff.Length]), ("d", md),
                        ("mt", m == 0 && p.Index % 4 == 1 ? "テレビ電話" : "居宅訪問"));
                }
            }

            /* ---------- 事故・苦情・身体的拘束 ---------- */
            var sp1 = clients.First(c => c.Group == "sp");
            var sp2 = clients.Where(c => c.Group == "sp").Skip(1).First();
            var home1 = clients.First(c => c.Group == "home");
            Ins("""
                INSERT INTO dbo.T_Incident (OfficeId, ClientId, Kind, Category, OccurredAt, Place, Severity, Description, ImmediateAction, FamilyNotifiedAt,
                    MunicipalityRequired, FirstReportOn, FinalReportOn, Cause, Prevention, Status)
                VALUES (@o, @c, N'事故', N'転倒', @at, N'居室', N'受診(治療あり)', N'夜間トイレに向かう途中でふらつき転倒。右手首の痛みを訴える。', N'看護職員が確認し整形外科受診。骨折なし。',
                    @at, 1, @f, @f2, N'夜間の足元が暗かった', N'足元灯を設置し、夜間巡視時に声掛けを行う。', N'完了')
                """, ("o", o["sp"]), ("c", sp1.Id), ("at", today.AddDays(-40).AddHours(2)), ("f", today.AddDays(-38)), ("f2", today.AddDays(-20)));
            Ins("""
                INSERT INTO dbo.T_Incident (OfficeId, ClientId, Kind, Category, OccurredAt, Place, Severity, Description, ImmediateAction, FamilyNotifiedAt, MunicipalityRequired, Status)
                VALUES (@o, @c, N'事故', N'転倒', @at, N'食堂', N'入院', N'車いすから立ち上がろうとして転倒。左大腿部を強打。', N'救急搬送。大腿骨頸部骨折の診断で入院。', @at, 1, N'対応中')
                """, ("o", o["sp"]), ("c", sp2.Id), ("at", today.AddDays(-7).AddHours(11)));
            Ins("""
                INSERT INTO dbo.T_Incident (OfficeId, ClientId, Kind, Category, OccurredAt, Place, Severity, Description, ImmediateAction, Status)
                VALUES (@o, @c, N'ヒヤリハット', N'誤薬・与薬もれ', @at, N'利用者宅', N'なし', N'服薬カレンダーの昼の薬が残っていた。', N'訪問時に気づき服薬を確認。家族とサ責に報告。', N'対応中')
                """, ("o", o["hv"]), ("c", home1.Id), ("at", today.AddDays(-3).AddHours(13)));
            Ins("""
                INSERT INTO dbo.T_Complaint (OfficeId, ClientId, ReceivedOn, Channel, Content, Response, ResolvedOn)
                VALUES (@o, @c, @d, N'家族', N'送迎の到着時間が毎回ばらつく。', N'送迎ルートを見直し、到着予定を前日に電話連絡するよう改善。', @r)
                """, ("o", o["dc"]), ("c", clients[2].Id), ("d", today.AddDays(-25)), ("r", today.AddDays(-18)));
            Ins("""
                INSERT INTO dbo.T_Restraint (ClientId, OfficeId, Method, StartAt, PlannedEndAt, Urgency, NonAlternative, Temporary, Reason, MentalPhysical, DecidedBy, FamilyExplainedOn, NextReviewOn)
                VALUES (@c, @o, N'点滴中のみ両上肢をミトン型手袋で保護', @s, @e, 1, 1, 1, N'点滴の自己抜去を繰り返し、出血の危険が高い。見守り強化等の代替策を試したが防げなかった。',
                    N'発熱あり、せん妄症状', N'身体拘束適正化委員会(施設長・看護・相談員・介護リーダー)', @s, @r)
                """, ("c", sp2.Id), ("o", o["sp"]), ("s", today.AddDays(-2)), ("e", today.AddDays(3)), ("r", today.AddDays(1)));

            /* ---------- 委員会・研修・訓練・指針 ---------- */
            void Committee(string off, string subject, int daysAgo) => Ins("""
                INSERT INTO dbo.T_Committee (OfficeId, Subject, HeldOn, Online, Attendees, Minutes, SharedOn)
                VALUES (@o, @s, @d, 0, N'管理者、各職種代表', N'前回からの事例を共有し対策を確認した。', @d)
                """, ("o", o[off]), ("s", subject), ("d", today.AddDays(-daysAgo)));
            void Training(string off, string kind, string subject, int daysAgo) => Ins("""
                INSERT INTO dbo.T_Training (OfficeId, Kind, Subject, HeldOn, Title, Participants, Content)
                VALUES (@o, @k, @s, @d, @t, 12, N'事例検討とグループワーク')
                """, ("o", o[off]), ("k", kind), ("s", subject), ("d", today.AddDays(-daysAgo)), ("t", $"{subject}{kind}"));
            foreach (var off in o.Keys)
            {
                var facility = off is "sp" or "gh";
                Committee(off, "虐待防止", off == "dc" ? 400 : 120);          // 通所は1年超未開催(警告)
                Committee(off, "感染対策", facility ? 60 : 100);
                if (facility)
                {
                    Committee(off, "身体拘束適正化", off == "gh" ? 120 : 45);   // GH は3か月超(警告)
                    Committee(off, "事故防止", 50);
                }
                foreach (var subject in new[] { "虐待防止", "感染症", "BCP" })
                    Training(off, "研修", subject, facility ? 90 : 200);
                if (facility) Training(off, "研修", "身体拘束適正化", 100);
                Training(off, "訓練", "感染症", facility ? 150 : 300);
                Training(off, "訓練", "BCP", off == "hv" ? 420 : 160);       // 訪問介護はBCP訓練が1年超(警告)
                foreach (var g in new[] { "虐待防止", "感染対策", "BCP(感染症)", "BCP(自然災害)", "ハラスメント" })
                {
                    if (off == "gh" && g == "BCP(自然災害)") continue;      // GH の自然災害BCP未策定(警告)
                    Ins("INSERT INTO dbo.T_Guideline (OfficeId, Subject, EstablishedOn, ReviewedOn, Responsible) VALUES (@o, @s, @e, @r, N'管理者')",
                        ("o", o[off]), ("s", g), ("e", today.AddYears(-2)), ("r", today.AddMonths(-5)));
                }
                if (facility)
                    foreach (var g in new[] { "身体拘束適正化", "事故防止" })
                        Ins("INSERT INTO dbo.T_Guideline (OfficeId, Subject, EstablishedOn, Responsible) VALUES (@o, @s, @e, N'管理者')", ("o", o[off]), ("s", g), ("e", today.AddYears(-2)));
            }

            /* ---------- 勤務実績(前月・当月) ---------- */
            foreach (var (off, list) in staff)
            {
                foreach (var s in list)
                {
                    for (var d = from; d < today; d = d.AddDays(1))
                    {
                        var weekend = d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
                        // 施設・GH はシフト制で週5日、それ以外は平日勤務
                        var works = off is "sp" or "gh" ? (d.DayOfYear + s.Id) % 7 < 5 : !weekend;
                        if (!works) continue;
                        if (s.Emp == "非常勤" && (d.DayOfYear + s.Id) % 2 == 0) continue;
                        var hours = s.Emp == "非常勤" ? 5m : 8m;
                        if (s.Emp == "常勤兼務")
                        {
                            Ins("INSERT INTO dbo.T_Shift (StaffId, OfficeId, WorkDate, JobRole, Hours) VALUES (@s, @o, @d, @r, 4)", ("s", s.Id), ("o", o[off]), ("d", d), ("r", s.Role));
                            Ins("INSERT INTO dbo.T_Shift (StaffId, OfficeId, WorkDate, JobRole, Hours) VALUES (@s, @o, @d, @r, 4)", ("s", s.Id), ("o", o[off]), ("d", d),
                                ("r", s.Role == "管理者" ? "介護職員" : s.Role == "サービス提供責任者" ? "介護職員" : "管理者"));
                        }
                        else
                            Ins("INSERT INTO dbo.T_Shift (StaffId, OfficeId, WorkDate, JobRole, Hours) VALUES (@s, @o, @d, @r, @h)", ("s", s.Id), ("o", o[off]), ("d", d), ("r", s.Role), ("h", hours));
                    }
                }
            }

            /* ---------- LIFE ---------- */
            foreach (var c in clients.Where(c => c.Group is "sp" or "gh"))
            {
                var ago = c.Id % 5 == 0 ? 110 : 40;   // 一部は3か月超で未提出(警告)
                Ins("INSERT INTO dbo.T_LifeSubmission (ClientId, OfficeId, AssessedOn, SubmittedOn, AddOnName) VALUES (@c, @o, @a, @s, N'科学的介護推進体制加算')",
                    ("c", c.Id), ("o", o[c.Group]), ("a", today.AddDays(-ago - 5)), ("s", today.AddDays(-ago)));
            }
        });
    }
}
