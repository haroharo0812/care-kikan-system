# care-kikan-system の機能説明書・システム仕様書 JSON を、ソースから抜き出した情報で組み立てる
import json, os, re

P = r"C:\Users\HideoA\Desktop\Calude\care-kikan-system"
SRC = os.path.join(P, "src")
OUT = os.path.join(P, "docs", "_docsrc")
IMG = "img/"

def rd(*p):
    return open(os.path.join(SRC, *p), encoding="utf-8").read()

# ---------- スキーマ ----------
schema = rd("CareErp.Core", "Data", "Schema.sql")
tables = []  # (name, comment, [ (col, type, null, key, comment) ])
for m in re.finditer(r"((?:--[^\n]*\n)*)IF OBJECT_ID\('dbo\.(\w+)'\) IS NULL\s*CREATE TABLE dbo\.\w+ \((.*?)\n\);", schema, re.S):
    pre, name, body = m.group(1), m.group(2), m.group(3)
    tcomment = " ".join(x.strip("- ").strip() for x in pre.strip().splitlines() if x.strip())
    cols = []
    for line in body.splitlines():
        line = line.rstrip().rstrip(",")
        if not line.strip():
            continue
        comment = ""
        if "--" in line:
            line, comment = line.split("--", 1)
            line = line.rstrip().rstrip(",")
            comment = comment.strip()
        s = line.strip()
        if s.startswith("CONSTRAINT"):
            cols.append(("(制約)", "", "", "", s.replace("CONSTRAINT ", "") + (" " + comment if comment else "")))
            continue
        mm = re.match(r"(\w+)\s+(.*)$", s)
        col, rest = mm.group(1), mm.group(2)
        tm = re.match(r"(\w+(?:\([\d,]+\))?)(.*)$", rest)
        typ, rest2 = tm.group(1), tm.group(2)
        null = "不可" if "NOT NULL" in rest2 else "可"
        keys = []
        if "IDENTITY" in rest2: typ += " IDENTITY"
        if "PRIMARY KEY" in rest2: keys.append("PK")
        if re.search(r"\bUNIQUE\b", rest2): keys.append("一意")
        r = re.search(r"REFERENCES dbo\.(\w+)\((\w+)\)", rest2)
        if r: keys.append(f"FK→{r.group(1)}")
        d = re.search(r"DEFAULT ([^\s,]+(?:\(\))?)", rest2)
        if d: keys.append("既定 " + d.group(1).replace("N'", "'"))
        if "PK" in keys: null = "不可"
        if "PK" in keys and "IDENTITY" in typ and not comment: comment = "主キー(自動採番)"
        cols.append((col, typ, null, " / ".join(keys), comment))
    tables.append((name, tcomment, cols))
assert len(tables) == 26, len(tables)

TABLE_JP = {
    "M_Setting": "システム設定", "M_ServiceType": "サービス種類", "M_TreatmentRate": "処遇改善加算率", "M_RetentionRule": "記録保存ルール",
    "M_AreaUnitPrice": "地域区分単価", "M_CareLevel": "要介護状態区分・区分支給限度基準額", "M_ServiceCode": "サービスコード(単位数表)",
    "M_Office": "事業所", "M_StaffingRule": "人員基準", "M_ComplianceRule": "運営基準ルール", "M_Staff": "職員",
    "T_Client": "利用者", "T_Contract": "契約・重要事項説明", "T_CarePlan": "ケアプラン・個別サービス計画", "T_Monitoring": "モニタリング",
    "T_ServiceRecord": "サービス提供記録", "T_Billing": "月次請求結果", "T_Incident": "事故・ヒヤリハット・虐待疑い", "T_Complaint": "苦情",
    "T_Restraint": "身体的拘束等の記録", "T_Committee": "委員会の開催記録", "T_Training": "研修・訓練の実施記録", "T_Guideline": "指針・計画の整備",
    "T_Shift": "勤務実績", "T_LifeSubmission": "LIFEデータ提出", "T_AuditLog": "操作ログ",
}

# ---------- エンティティ定義 ----------
ents_src = rd("CareErp.Core", "Meta", "Entities.cs")
ents = {}
for m in re.finditer(r"public static readonly EntityDef (\w+) = new\(\)\s*\{(.*?)\n    \};", ents_src, re.S):
    var, body = m.group(1), m.group(2)
    def g(k, default=None):
        mm = re.search(k + r' = "([^"]*)"', body)
        return mm.group(1) if mm else default
    e = {"var": var, "key": g("Key"), "title": g("Title"), "group": g("Group"), "table": g("Table"), "desc": g("Description", "")}
    er = re.search(r"EditRole = Roles\.(\w+)", body)
    e["role"] = {"Admin": "管理者", "Manager": "事業所長", "Staff": "職員", "Clerk": "事務"}[er.group(1)] if er else "職員"
    for k in ["AllowInsert", "AllowUpdate", "AllowDelete", "Sensitive"]:
        mm = re.search(k + r" = (true|false)", body)
        e[k] = (mm.group(1) == "true") if mm else (k != "Sensitive")
    ls = re.search(r'ListSql = (?:"""(.*?)"""|"([^"]*)")', body, re.S)
    sql = ls.group(1) or ls.group(2)
    sel = re.split(r"\bFROM\b", sql, maxsplit=1)[0]
    e["cols"] = [a for a in re.findall(r"\bAS (\w[\w・()]*)", sel) if a != "ID" and not re.match(r"[A-Z]+\b", a)]
    e["where"] = "WHERE" in sql.split("FROM", 1)[1] if "FROM" in sql else False
    fields = []; labels = {}
    fm = re.search(r"Fields =\s*\[(.*?)\n        \],", body, re.S)
    if fm:
        for f in re.finditer(r'new\("(\w+)", "([^"]+)", FieldKind\.(\w+)\)(?: \{(.*?)\})?,(?:\n|$)', fm.group(1)):
            col, label, kind, opts = f.group(1), f.group(2), f.group(3), f.group(4) or ""
            req = "Required = true" in opts
            info = []
            ch = re.search(r'Choices = \[([^\]]*)\]', opts)
            if ch:
                info.append("選択肢: " + "/".join(re.findall(r'"([^"]+)"', ch.group(1))))
            else:
                ch2 = re.search(r"Choices = (\w+(?:\.\w+)*)", opts)
                if ch2: info.append("選択肢: " + {"JobRoles": "職種11種", "CommitteeSubjects": "委員会6種", "TrainingSubjects": "テーマ8種",
                                                  "GuidelineSubjects": "指針7種", "Roles.All": "管理者/事業所長/職員/事務",
                                                  "TreatmentRates.Grades": "なし/Ⅰ/Ⅱ/Ⅲ/Ⅳ/Ⅰイ/Ⅰロ/Ⅱイ/Ⅱロ/一律"}.get(ch2.group(1), ch2.group(1)))
                elif "TreatmentRates.Grades.Skip(1)" in opts: info.append("選択肢: Ⅰ/Ⅱ/Ⅲ/Ⅳ/Ⅰイ/Ⅰロ/Ⅱイ/Ⅱロ/一律")
            lk = re.search(r"LookupSql = (\w+)", opts)
            if lk: info.append("候補: " + {"OfficeLookup": "稼働中の事業所", "ClientLookup": "利用者(終了は後ろ)", "StaffLookup": "在職中の職員",
                                          "ServiceTypeLookup": "サービス種類", "CareLevelLookup": "要介護状態区分", "ServiceCodeLookup": "有効なサービスコード",
                                          "PlanLookup": "計画(新しい順)"}[lk.group(1)])
            ml = re.search(r"MaxLength = (\d+)", opts)
            if ml: info.append(f"{ml.group(1)}文字以内")
            df = re.search(r"Default = (?:\(\) => )?([^,}]+?)(?:,| \}|$)", opts)
            if df:
                dv = df.group(1).strip().replace("Today", "今日").replace("DateTime.今日", "今日").replace("DateTime.Now", "現在日時")
                dv = dv.replace("Roles.Staff", "職員").replace("m", "") if re.match(r"^[\d.]+m$", dv) else dv.replace("Roles.Staff", "職員")
                dv = dv.strip('"')
                dv = {"true": "オン", "今日.AddDays(7)": "今日+7日", "今日.AddMonths(6).AddDays(-1)": "今日から6か月後の前日",
                      "現在日時.AddDays(1)": "現在日時+1日"}.get(dv, dv)
                if dv: info.append("既定: " + dv)
            ht = re.search(r'Hint = "([^"]+)"', opts)
            if ht: info.append(ht.group(1))
            if "KeyOnInsertOnly = true" in opts: info.append("登録後は変更不可")
            if "ReadOnly = true" in opts: info.append("表示のみ")
            kj = {"Text": "文字", "Memo": "複数行", "Int": "整数", "Decimal": "数値", "Date": "日付", "DateTime": "日時", "Time": "時刻",
                  "Bool": "チェック", "Choice": "選択", "Lookup": "参照選択"}[kind]
            labels[col] = label; fields.append((label + (" *" if req else ""), f"{kj}。" + "。".join(info) if info else kj))
    e["fields"] = fields; e["labels"] = labels
    vb = body
    e["errors"] = re.findall(r'r\.Errors\.Add\(\$?"([^"]+)"\)', vb)
    e["warnings"] = re.findall(r'r\.Warnings\.Add\(\$?"([^"]+)"\)', vb)
    ents[e["key"]] = e
# サービス提供記録の突合チェック
rr = ents_src.split("public static class ServiceRecordRules", 1)[1]
ents["record"]["errors"] = [re.sub(r"\{[^}]+\}", "…", x) for x in re.findall(r'r\.Errors\.Add\(\$?"([^"]+)"\)', rr)]
assert len(ents) == 25, len(ents)

SHOT = {
    "client": "02_利用者.png", "contract": "03_契約_重要事項説明.png", "careplan": "04_ケアプラン_個別サービス計画.png", "monitoring": "05_モニタリング.png",
    "record": "06_サービス提供記録.png", "life": "07_LIFEデータ提出.png", "incident": "09_事故_ヒヤリハット_虐待疑い.png", "complaint": "10_苦情.png",
    "restraint": "11_身体的拘束等の記録.png", "committee": "12_委員会の開催記録.png", "training": "13_研修_訓練の実施記録.png", "guideline": "14_指針_計画の整備.png",
    "shift": "15_勤務実績.png", "staff": "17_職員.png", "office": "18_事業所.png", "servicetype": "19_サービス種類.png", "treatmentrate": "20_処遇改善加算率.png",
    "servicecode": "21_サービスコード(単位数表).png", "carelevel": "22_区分支給限度基準額.png", "areaprice": "23_地域区分単価.png", "staffingrule": "24_人員基準.png",
    "compliancerule": "25_運営基準ルール.png", "retentionrule": "26_記録保存ルール(指定権者別).png", "setting": "27_システム設定.png", "audit": "29_操作ログ.png",
}
def dlg(k):
    e = ents[k]
    return f"D_{k}_{e['title'].replace('・', '_')}.png"

def toolbar_items(e):
    it = []
    if e["AllowInsert"]: it.append(("新規", f"入力ダイアログを新規登録モードで開く({e['role']}以上で有効)。"))
    if e["fields"]: it.append(("編集 / 参照", f"選択行の入力ダイアログを開く。{e['role']}以上は「編集」、それ未満または更新不可の画面は「参照」(読み取り専用)。行のダブルクリック・Enter キーでも開く。" if e["AllowUpdate"] else "選択行を参照する(この画面は更新不可)。"))
    if e["AllowDelete"]: it.append(("削除", "確認メッセージ(はい/いいえ)の後に選択行を削除する。他のデータから参照されている行は削除できない。"))
    it.append(("再読込", "一覧を DB から読み直す。"))
    it.append(("CSV出力", "表示中(絞り込み後)の一覧を UTF-8(BOM 付き)の CSV で出力フォルダーに保存し、フォルダーを開くか確認する。"))
    it.append(("絞り込み欄", "入力した文字を含む行だけを表示する(全列が対象)。右に件数を表示する。"))
    if e["key"] == "staff": it.append(("パスワード設定", "管理者のみ表示。選択した職員のパスワードを設定する(パスワード設定ダイアログ)。"))
    return it

def entity_section(k, extra_blocks=None, note=None):
    e = ents[k]
    blocks = [{"p": e["desc"]}]
    flags = []
    if not e["AllowInsert"]: flags.append("新規登録不可")
    if not e["AllowUpdate"]: flags.append("更新不可")
    if not e["AllowDelete"]: flags.append("削除不可")
    blocks.append({"p": f"対象テーブル: {e['table']}。編集できる権限: {e['role']}以上(それ未満は閲覧のみ)。" + (f"この画面は{ '・'.join(flags) }。" if flags else "")
                   + ("利用者の個人情報を含むため、一覧の表示と 1 件の参照も操作ログに記録する。" if e["Sensitive"] else "")})
    blocks.append({"img": IMG + SHOT[k], "cap": f"{e['title']} 一覧", "desc": f"上部に画面名と説明、その下にツールバー(" + "・".join(x[0] for x in toolbar_items(e)) + f")、中央に一覧を表示する。"
                   + ("" if not e["where"] else "一覧は直近の期間に絞って表示する。")})
    blocks.append({"h3": "ツールバー"})
    blocks.append({"items": toolbar_items(e), "head": "ボタン・入力欄"})
    blocks.append({"h3": "一覧の列"})
    blocks.append({"p": "、".join(e["cols"]) + "(先頭のキー列は非表示)。"})
    if e["fields"]:
        if os.path.exists(os.path.join(OUT, "img", dlg(k))):
            blocks.append({"img": IMG + dlg(k), "cap": f"{e['title']} 入力ダイアログ", "width": "75%",
                           "desc": f"「{'新規' if e['AllowInsert'] else '編集'}」で開く入力ダイアログ。上部に記録の根拠となる説明、左に項目名(* は必須)、中央に入力欄、右に入力の補足を表示する。下部の「保存」で検査して保存し、「キャンセル」で閉じる。"})
        blocks.append({"h3": "入力項目"})
        blocks.append({"items": e["fields"], "head": "項目(* 必須)"})
        if e["errors"] or e["warnings"]:
            blocks.append({"h3": "入力チェック"})
            rows = [("エラー(保存不可)", x) for x in e["errors"]] + [("警告(確認のうえ保存可)", x) for x in e["warnings"]]
            blocks.append({"items": rows, "head": "区分"})
    if note: blocks.append({"note": note})
    if extra_blocks: blocks += extra_blocks
    return {"title": e["title"], "break": True, "blocks": blocks}

COVER = [["版数", "第 1.0 版"], ["発行日", "2026-10-25"], ["対象", "高齢者ケア事業 基幹システム 1.0.0 (CareErp.App)"],
         ["動作環境", "Windows 10/11 ・ .NET 10 デスクトップランタイム ・ SQL Server Express (.\\SQLEXPRESS)"]]
SYS = "高齢者ケア事業 基幹システム"
SUB = "介護保険事業の利用者・ケアプラン・サービス記録・月次請求・法令点検を一気通貫で扱う C# WinForms + SQL Server のデスクトップアプリ"

# ============================== 機能説明書 ==============================
screens = [
    ("SC-00", "ログイン", "起動時", "ログイン ID とパスワードで認証する"),
    ("SC-01", "ダッシュボード", "(先頭)", "法令・運営基準の期限・義務の点検結果"),
]
menu_order = [("利用者・サービス", ["client", "contract", "careplan", "monitoring", "record", "life"]), ("請求", ["billing"]),
              ("リスク管理・権利擁護", ["incident", "complaint", "restraint"]), ("運営基準(委員会・研修)", ["committee", "training", "guideline"]),
              ("職員・人員基準", ["shift", "staffing", "staff"]), ("マスタ・管理", ["office", "retention", "audit", "law"]),
              ("制度マスタ", ["servicetype", "treatmentrate", "servicecode", "carelevel", "areaprice", "staffingrule", "compliancerule", "retentionrule", "setting"])]
SPECIAL = {"billing": ("月次請求・会計連携", "提供月の実績から請求額を計算・確定し CSV を出す"), "staffing": ("人員基準チェック", "勤務実績から常勤換算し基準と照合"),
           "retention": ("記録の保存期限", "保存期間を過ぎた契約の一覧"), "law": ("法令・基準の根拠一覧", "判定・計算が前提とする法令等22項目")}
n = 2
for grp, keys in menu_order:
    for k in keys:
        if k in SPECIAL:
            screens.append((f"SC-{n:02d}", SPECIAL[k][0], grp, SPECIAL[k][1]))
        else:
            e = ents[k]
            screens.append((f"SC-{n:02d}", e["title"], grp, e["desc"].split("。")[0]))
        n += 1
dialogs = [("DL-01", "入力ダイアログ(汎用)", "一覧の新規/編集/参照", "画面ごとの入力項目を定義から組み立てて表示・検査・保存する"),
           ("DL-02", "パスワード設定(変更)", "ファイル>パスワード変更 / 職員>パスワード設定", "自分のパスワード変更、または管理者による職員のパスワード設定"),
           ("DL-03", "確認・お知らせ・エラー", "各操作", "Windows 標準のメッセージボックス(はい/いいえ、OK)")]

fs = {"system": SYS, "doc": "機能説明書", "subtitle": SUB, "out": "../機能説明書.pdf", "cover": COVER, "chapters": []}
C = fs["chapters"]
C.append({"title": "はじめに", "sections": [
    {"title": "本書の目的", "blocks": [{"p": "本書は「高齢者ケア事業 基幹システム」(以下、本システム)の全画面と操作を、実際の画面イメージとともに説明する。画面ごとに、画面上のボタン・入力欄・一覧の列・入力チェックを漏れなく記載する。"},
        {"p": "画面イメージは、本システムに組み込まれた撮影機能(--shots)を撮影専用のデータベース(CareErpDb_DocShot、撮影後に削除)に対して実行して取得した。表示されている利用者・職員・事業所はすべて架空のサンプルデータである。"}]},
    {"title": "システムの概要", "blocks": [{"p": "本システムは介護保険事業者(居宅・通所・施設・居住系)向けの業務管理システムで、利用者の受付からケアプラン、サービス提供記録、月次請求、法令・運営基準の点検までを 1 つの画面で扱う。"},
        {"items": [("利用者・契約", "被保険者証・負担割合証の内容、重要事項説明と契約、個人情報の利用同意を記録する。"),
                   ("計画・記録", "ケアプラン・個別サービス計画、モニタリング、サービス提供記録、LIFE へのデータ提出を記録する。提供記録は認定期間・サービス種類・要介護度と突合する。"),
                   ("月次請求", "提供記録から介護給付費・利用者負担を計算する(区分支給限度基準額の超過、処遇改善加算、地域区分単価を反映)。確定・請求済の状態管理と、明細・会計連携 CSV を出力する。"),
                   ("リスク管理・権利擁護", "事故・ヒヤリハット・虐待疑い、苦情、身体的拘束等(三要件)を記録する。"),
                   ("運営基準", "委員会・研修・訓練・指針の実施状況を記録し、実施間隔をルールで管理する。"),
                   ("職員・人員基準", "職員、勤務実績を管理し、常勤換算で人員基準を判定する。給与連携 CSV を出力する。"),
                   ("法令点検", "ダッシュボードで認定期限・計画・モニタリング・事故報告・身体拘束・委員会/研修・指針・指定更新・資格・LIFE・人員基準を毎回点検する。"),
                   ("制度マスタ", "サービス種類、処遇改善加算率、単位数表、区分支給限度基準額、地域区分単価、人員基準、運営基準ルール、記録保存ルール、システム設定を画面から更新できる。"),
                   ("セキュリティ", "ログイン認証(5 回失敗で 15 分ロック)、権限 4 段階、被保険者番号の伏字、操作ログ(追記のみ・改ざん防止)。")], "head": "主な機能"}]},
    {"title": "動作環境", "blocks": [{"table": {"head": ["項目", "内容"], "widths": ["40mm", ""], "rows": [
        ["OS", "Windows 10 / 11(64 ビット)"], ["実行環境", ".NET 10 デスクトップランタイム(net10.0-windows、Windows フォーム)"],
        ["データベース", "SQL Server(既定は同じ PC の .\\SQLEXPRESS、Windows 認証)。DB 名 CareErpDb は初回起動時に自動作成する"],
        ["画面サイズ", "メイン画面は 1440×900(最小 1100×700)。高 DPI(PerMonitorV2)対応"], ["フォント", "Meiryo UI"]]}}]},
    {"title": "起動と終了", "blocks": [
        {"ul": ["CareErp.App.exe を起動する(Release 発行物は publish フォルダー)。",
                "起動時に appsettings.json の接続文字列で SQL Server に接続し、DB が無ければ作成してスキーマ・制度マスタを投入する。事業所が 0 件のときは動作確認用のサンプルデータ(架空の 5 事業所)を投入する。",
                "ログインできる管理者が 1 人もいない場合は、初期管理者(ログイン ID admin)を自動作成する。初期パスワードはログイン画面の下に表示される(本書には記載しない)。初回ログイン後に変更すること。",
                "DB に接続できない場合は「起動エラー」のメッセージを表示して終了する。SQL Server が起動しているか、接続文字列を確認する。",
                "終了は メニュー「ファイル>終了」またはウィンドウの閉じるボタン。「ファイル>ログアウト」でログイン画面に戻る。"]}]},
    {"title": "権限とアカウント", "blocks": [{"p": "職員マスタの「システム権限」で 4 種類の権限を割り当てる。権限の強さは 管理者 > 事業所長 > 職員 = 事務 である。"},
        {"table": {"head": ["権限", "主にできること"], "widths": ["30mm", ""], "rows": [
            ["管理者", "すべての操作。事業所・制度マスタの編集、職員のパスワード設定、操作ログの閲覧(メニューに表示されるのは管理者だけ)"],
            ["事業所長", "職員マスタの編集、請求の確定・確定取消・請求済への変更、被保険者番号の全桁表示"],
            ["職員", "利用者・計画・記録・リスク管理・運営基準・勤務実績の登録と編集"],
            ["事務", "職員と同じ範囲に加えて請求計算(職員と同格。請求計算ボタンは事務以上で有効)"]]}},
        {"p": "サンプルデータには admin(管理者)のほか、manager(事業所長)、staff(職員)、clerk(事務)のログイン ID を持つ職員が含まれる。"}]},
    {"title": "用語", "blocks": [{"items": [("区分支給限度基準額", "居宅サービスの 1 か月あたりの支給上限(単位)。超えた分は全額利用者負担。"),
        ("地域区分単価", "1 単位の単価(円)。事業所所在地の級地とサービス種類の人件費割合で決まる。"),
        ("処遇改善加算", "介護職員等処遇改善加算。所定単位数×加算率で、限度額管理の対象外。"),
        ("常勤換算", "勤務延時間 ÷ 常勤の勤務すべき時間 で表す員数。"), ("指定権者", "事業所を指定した都道府県・市町村。記録の保存期間は指定権者の条例で異なる。"),
        ("LIFE", "科学的介護情報システム。加算の要件としてデータを提出する。"), ("国保連", "国民健康保険団体連合会。介護給付費の請求先。")], "head": "用語"}]},
]})

C.append({"title": "画面構成", "sections": [
    {"title": "画面一覧", "blocks": [{"p": f"本システムの画面は、ログイン画面、メイン画面の左メニューから開く業務画面 {len(screens)-1} 件(管理者のみの操作ログを含む)と、ダイアログ 3 種である。"},
        {"table": {"head": ["画面 ID", "画面名", "メニューの分類", "概要"], "widths": ["16mm", "44mm", "34mm", ""], "rows": [list(x) for x in screens]}},
        {"table": {"head": ["ID", "ダイアログ", "開き方", "概要"], "widths": ["16mm", "40mm", "44mm", ""], "rows": [list(x) for x in dialogs]}}]},
    {"title": "画面遷移", "blocks": [{"diagram": """<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 760 300' width='100%' font-family='Meiryo UI, sans-serif' font-size='12'>
<defs><marker id='a' markerWidth='8' markerHeight='8' refX='7' refY='4' orient='auto'><path d='M0,0 L8,4 L0,8 z' fill='#52606d'/></marker></defs>
<rect x='10' y='120' width='110' height='50' rx='6' fill='#e4f2ed' stroke='#2e7d6a'/><text x='65' y='150' text-anchor='middle'>ログイン</text>
<rect x='170' y='40' width='190' height='220' rx='6' fill='#f7faf9' stroke='#2e7d6a'/><text x='265' y='62' text-anchor='middle' font-weight='bold'>メイン画面</text>
<text x='185' y='88'>左メニュー(ツリー)</text><text x='185' y='110'>・ダッシュボード</text><text x='185' y='130'>・一覧画面(25 種)</text><text x='185' y='150'>・月次請求 / 人員基準</text><text x='185' y='170'>・保存期限 / 法令根拠</text>
<text x='185' y='200'>メニュー: ファイル / ヘルプ</text><text x='185' y='222'>状態表示: ログイン・DB・日付</text>
<rect x='430' y='30' width='200' height='46' rx='6' fill='#eef3fb' stroke='#1e5aa8'/><text x='530' y='58' text-anchor='middle'>入力ダイアログ(新規/編集/参照)</text>
<rect x='430' y='100' width='200' height='46' rx='6' fill='#eef3fb' stroke='#1e5aa8'/><text x='530' y='128' text-anchor='middle'>パスワード設定</text>
<rect x='430' y='170' width='200' height='46' rx='6' fill='#eef3fb' stroke='#1e5aa8'/><text x='530' y='198' text-anchor='middle'>確認・お知らせ・エラー</text>
<rect x='430' y='240' width='200' height='46' rx='6' fill='#fff8e1' stroke='#d9a400'/><text x='530' y='268' text-anchor='middle'>エクスプローラー(CSV フォルダー)</text>
<line x1='120' y1='145' x2='168' y2='145' stroke='#52606d' marker-end='url(#a)'/><text x='126' y='138' font-size='10'>認証OK</text>
<line x1='360' y1='80' x2='428' y2='55' stroke='#52606d' marker-end='url(#a)'/><line x1='360' y1='120' x2='428' y2='122' stroke='#52606d' marker-end='url(#a)'/>
<line x1='360' y1='170' x2='428' y2='192' stroke='#52606d' marker-end='url(#a)'/><line x1='360' y1='220' x2='428' y2='262' stroke='#52606d' marker-end='url(#a)'/>
<path d='M265,262 C265,295 65,295 65,172' fill='none' stroke='#52606d' stroke-dasharray='4 3' marker-end='url(#a)'/><text x='120' y='290' font-size='10'>ファイル>ログアウト</text>
</svg>""", "cap": "画面遷移", "desc": "ログインに成功するとメイン画面を開く。業務画面はメイン画面の右側に切り替えて表示し、入力・パスワード・確認はダイアログで開く。ログアウトするとログイン画面に戻る。"}]},
    {"title": "メイン画面と共通の操作", "blocks": [
        {"img": IMG + "01_ダッシュボード.png", "cap": "メイン画面(ダッシュボード表示中)", "desc": "上部にメニューバー、左に業務メニューのツリー、右に選んだ業務画面、最下部に状態表示(ログイン ID と権限、接続先 DB、今日の日付)を表示する。タイトルバーにはログイン者の氏名と権限が出る。"},
        {"h3": "メニューバー"},
        {"items": [("ファイル > パスワード変更", "自分のパスワードを変更する(現在のパスワードの入力が必要)。"), ("ファイル > ログアウト", "操作ログに記録してログイン画面へ戻る。"),
                   ("ファイル > 終了", "アプリを終了する。"), ("ヘルプ > 法令・基準の根拠一覧", "法令・基準の根拠一覧画面を開く。"),
                   ("ヘルプ > CSV出力フォルダを開く", "CSV の出力フォルダー(既定は実行フォルダーの export)をエクスプローラーで開く。")], "head": "メニュー"},
        {"h3": "左メニュー"},
        {"p": "分類(利用者・サービス/請求/リスク管理・権利擁護/運営基準(委員会・研修)/職員・人員基準/マスタ・管理/制度マスタ)ごとに画面名を並べる。項目を選ぶと右側に画面を表示する。一度開いた画面は保持し、再表示のたびに一覧を読み直す。「操作ログ」は管理者でログインしたときだけ表示される。"},
        {"h3": "一覧画面の共通操作"},
        {"items": [("新規 / 編集(参照) / 削除", "入力ダイアログを開く。権限が足りない場合はボタンが無効になり、件数の右に「(閲覧のみ:編集は◯◯以上)」と表示する。"),
                   ("再読込", "一覧を読み直す。"), ("CSV出力", "表示中の一覧を CSV(UTF-8 BOM 付き)で保存し、保存先を開くか確認する。出力は操作ログに記録する。"),
                   ("絞り込み", "入力した文字を全列から部分一致で探して行を絞る。"), ("行のダブルクリック / Enter", "選択行の入力ダイアログを開く。"),
                   ("被保険者番号の伏字", "事業所長未満の権限では、一覧の被保険者番号を下 4 桁以外「*」で表示する。")], "head": "操作"},
        {"h3": "入力ダイアログの共通仕様"},
        {"ul": ["項目名の末尾の「*」は必須項目。日付の右のチェックを外すと未入力(空欄)になる。",
                "「保存」で、必須・桁数・選択肢・項目ごとの業務ルールを検査する。エラーがあればダイアログ下部に赤字で表示し、保存しない。",
                "警告(運営基準上の注意など)は「確認してください」のメッセージで表示し、「はい」で保存、「いいえ」で入力に戻る。",
                "同じコード・番号が既にある場合は「同じコード・番号のデータが既に登録されています。」と表示する。",
                "権限が足りない・更新不可の画面では「参照」として開き、入力欄は無効、ボタンは「閉じる」だけになる。"]}]},
]})

C.append({"title": "ログインとパスワード", "sections": [
    {"title": "ログイン画面", "blocks": [{"img": IMG + "00_ログイン.png", "cap": "ログイン画面", "width": "50%", "desc": "ログイン ID とパスワードを入力して「ログイン」で認証する。失敗理由は赤字で表示する。画面下に初期ユーザーの案内を表示する。"},
        {"items": [("ログインID", "職員マスタに登録したログイン ID。"), ("パスワード", "伏字で入力する。"), ("ログイン(Enter)", "認証する。成功するとメイン画面を開く。"),
                   ("終了(Esc)", "アプリを終了する。"), ("メッセージ欄", "「ログインIDまたはパスワードが違います。」「退職済みの職員はログインできません。」「ロック中です。HH:mm 以降に再度お試しください。」「失敗が続いたため15分間ロックしました。」などを表示する。")], "head": "画面要素"},
        {"note": "パスワードを 5 回続けて間違えると 15 分間ロックする。退職日を過ぎた職員はログインできない。ログインの成功・失敗は操作ログに記録する。"}]},
    {"title": "パスワード変更・設定", "blocks": [
        {"img": IMG + "P_パスワード変更.png", "cap": "パスワード変更(ファイル>パスワード変更)", "width": "50%", "desc": "現在のパスワード、新しいパスワード、確認用の再入力を入れて「設定」を押す。"},
        {"img": IMG + "P_パスワード設定.png", "cap": "パスワード設定(職員>パスワード設定、管理者のみ)", "width": "50%", "desc": "管理者が職員のパスワードを設定するときのダイアログ。現在のパスワード欄は表示されない。"},
        {"items": [("現在のパスワード", "自分のパスワード変更のときだけ表示。違うと「現在のパスワードが違います。」"), ("新しいパスワード", "8 文字以上で英字と数字を両方含める。"),
                   ("確認のため再入力", "新しいパスワードと一致しないと「確認用のパスワードが一致しません。」"), ("設定", "検査して保存する。保存するとロックと失敗回数も解除する。"), ("キャンセル", "閉じる。")], "head": "画面要素"}]},
]})

C.append({"title": "ダッシュボード(法令・運営基準の点検)", "sections": [
    {"title": "概要と画面", "blocks": [{"p": "開くたび(および「再点検」)に、法令・運営基準上の期限や義務を点検し、結果を一覧表示する。判定の日数・間隔は制度マスタ(システム設定・運営基準ルール)で変更できる。"},
        {"img": IMG + "01_ダッシュボード.png", "cap": "ダッシュボード", "desc": "上段のタイルに期限超過・要対応・注意の件数、利用中の利用者数、前月分の国保連請求締切日を表示する。一覧は区分(色分け)・期限の順に並ぶ。"},
        {"items": [("タイル", "期限超過(赤)、要対応(黄)、注意(青)の件数、利用者(利用中)の人数、前月分 請求締切(翌月 10 日)。"),
                   ("再点検", "点検をやり直す。"), ("分野", "分野で一覧を絞り込む(すべて/要介護認定/計画/モニタリング 等)。"), ("CSV出力", "表示中の点検結果を CSV に出力する。"),
                   ("一覧の列", "区分、分野、事業所、対象、期限、内容。区分ごとに行の背景色を変える。")], "head": "画面要素"}]},
    {"title": "点検項目", "blocks": [{"table": {"head": ["分野", "点検内容", "区分"], "widths": ["28mm", "", "30mm"], "rows": [
        ["要介護認定", "認定有効期間の切れ / 満了が CertWarnDays(既定 60 日)以内", "期限超過 / 要対応"], ["負担割合証", "有効期限切れ", "要対応"],
        ["計画", "最新計画の期間終了 / PlanWarnDays(既定 30 日)以内に終了 / 原案のまま / 計画期間外の提供実績", "期限超過 / 注意 / 要対応"],
        ["モニタリング", "居宅介護支援の利用者で前月のモニタリングなし / 直近 2 か月に居宅訪問なし", "期限超過"],
        ["事故報告・虐待通報", "市町村報告対象で第一報未登録(IncidentFirstReportDays 既定 5 日)/ 虐待疑いは通報を促す / 30 日以上未完了", "期限超過 / 要対応 / 注意"],
        ["身体的拘束", "解除予定超過 / 再検討日到来 / 実施中", "期限超過 / 要対応 / 注意"],
        ["委員会・研修・訓練", "運営基準ルールの間隔(月)を超えて未実施 / 期限 30 日前", "期限超過 / 注意"], ["指針・計画", "必要な指針・BCP が未整備", "期限超過"],
        ["指定更新", "指定有効期限切れ / DesignationWarnMonths(既定 6 か月)以内", "期限超過 / 要対応"],
        ["処遇改善加算", "届出区分が当月の加算率表に無い(令和 8 年 6 月改定の旧区分のまま)", "要対応"],
        ["資格", "介護支援専門員証の期限切れ・6 か月以内 / 無資格の介護職員で認知症介護基礎研修が未修了", "期限超過 / 要対応"],
        ["LIFE", "最終提出から LifeIntervalMonths(既定 3 か月)超 / 14 日以内に期限", "期限超過 / 注意"],
        ["人員基準", "前月の常勤換算・従事者数が必要数未満", "要対応"]]}}]},
]})

def grp_chapter(title, keys, intro, extra=None):
    secs = [entity_section(k) for k in keys]
    if extra:
        for i, s in extra: secs.insert(i, s)
    secs[0]["break"] = False
    return {"title": title, "sections": [{"title": "概要", "blocks": [{"p": intro}]}] + secs}

C.append(grp_chapter("利用者・サービス", ["client", "contract", "careplan", "monitoring", "record", "life"],
    "左メニュー「利用者・サービス」の 6 画面で、利用者の基本情報から契約、計画、モニタリング、サービス提供記録、LIFE 提出までを記録する。いずれも一覧画面と入力ダイアログで構成する(共通操作は 2.3 節)。"))
# 追加の画像
for s in C[-1]["sections"]:
    if s["title"] == "利用者":
        s["blocks"].append({"img": IMG + "31_利用者_編集ダイアログ.png", "cap": "利用者 編集ダイアログ(既存データ)", "width": "75%", "desc": "一覧で選んだ利用者を「編集」で開いた状態。登録済みの値が入っており、変更して「保存」すると更新し操作ログに記録する。"})
    if s["title"] == "サービス提供記録":
        s["blocks"].append({"img": IMG + "33_提供記録_突合エラー.png", "cap": "サービス提供記録 突合エラーの例", "width": "75%", "desc": "事業所のサービス種類と合わないサービスコード、認定有効期間外の提供日、要介護度の違うコードを入れて「保存」したときの表示。ダイアログ下部に理由を赤字で並べ、保存しない。"})

C.append({"title": "月次請求・会計連携", "sections": [
    {"title": "概要と画面", "blocks": [{"p": "サービス提供月を選び、その月のサービス提供記録から介護給付費(国保連請求額)と利用者負担を計算して保存する。結果は利用者×事業所ごとの明細になり、確定・請求済の状態で管理する。国保連への伝送は国保連伝送ソフト等で行う前提で、本システムは伝送しない。"},
        {"img": IMG + "08_月次請求_会計連携.png", "cap": "月次請求・会計連携", "desc": "提供月を選び「請求計算」を押した後の状態。上段に明細行数・費用総額・国保連請求・利用者請求(うち限度超過)・請求締切の合計を表示し、下の一覧に利用者×事業所ごとの明細を表示する。"},
        {"items": [("サービス提供月", "年月を上下ボタンで選ぶ(既定は前月)。変えると一覧を読み直す。"), ("請求計算", "事務以上で有効。その月の明細を計算し直す。状態が「計算済」の行だけを置き換え、確定・請求済の行は再計算しない(件数をお知らせに表示)。"),
                   ("確定", "事業所長以上。計算済の行を「確定」にする。"), ("確定取消", "事業所長以上。確定の行を「計算済」に戻す。"), ("請求済にする", "事業所長以上。確定の行を「請求済」にする。"),
                   ("明細CSV", "表示中の月の明細を CSV(請求明細_yyyyMM)に出力する。"), ("会計連携CSV", "事業所別の売上集計(会計連携_売上_yyyyMM)を CSV に出力する。"),
                   ("合計欄", "未計算のときは「未計算です。「請求計算」を押してください。」と請求締切を表示する。")], "head": "ボタン・入力欄"},
        {"h3": "一覧の列"}, {"p": "事業所番号、事業所、利用者コード、利用者、要介護度、負担割合、実績単位、限度超過単位、処遇改善単位、保険対象単位、単価、費用総額、保険請求額、利用者負担、限度超過負担、利用者請求額、状態。"}]},
    {"title": "計算のしかた", "blocks": [{"ul": ["単位数 = サービスコードの単位数 × 回数。区分支給限度基準額の対象サービスの合計が利用者の限度単位を超えた分は、月末に近い実績から割り当てて「限度超過単位」とし 10 割負担にする。",
        "処遇改善加算 = (実績単位 − 限度超過単位) × 加算率(1 単位未満四捨五入)。限度額管理の対象外。加算率は事業所の届出区分とサービス提供月で選ぶ。",
        "費用総額 = 保険対象単位 × 地域区分単価(1 円未満切捨て)。保険請求額 = 費用総額 × 給付率(10 − 負担割合)/10(1 円未満切捨て)。利用者負担 = 費用総額 − 保険請求額。",
        "限度超過負担 = 限度超過単位 × 単価(切捨て)。利用者請求額 = 利用者負担 + 限度超過負担。居宅介護支援など利用者負担なしのサービスは給付率 10 割。",
        "請求締切は提供月の翌月 10 日(暦日)。"]}]},
]})

C.append(grp_chapter("リスク管理・権利擁護", ["incident", "complaint", "restraint"],
    "事故・ヒヤリハット・虐待疑い、苦情、身体的拘束等の記録を扱う 3 画面。報告期限や三要件はダッシュボードと入力チェックで確認する。"))
for s in C[-1]["sections"]:
    if s["title"] == "事故・ヒヤリハット・虐待疑い":
        s["blocks"].append({"note": "保存時、程度が「受診(治療あり)」「入院」「死亡」、または区分が「虐待疑い」の場合は「市町村報告(通報)対象」を自動でオンにする。"})
    if s["title"] == "身体的拘束等の記録":
        s["blocks"].append({"img": IMG + "32_身体的拘束_三要件エラー.png", "cap": "身体的拘束 三要件を満たさない登録のエラー", "width": "75%", "desc": "切迫性だけにチェックを入れて「保存」したときの表示。三要件(切迫性・非代替性・一時性)をすべて満たさない登録はエラーとして保存しない。"})

C.append(grp_chapter("運営基準(委員会・研修)", ["committee", "training", "guideline"],
    "委員会の開催、研修・訓練の実施、指針・計画の整備状況を記録する 3 画面。必要な間隔は制度マスタ「運営基準ルール」で管理し、ダッシュボードで期限超過を警告する。"))

staffing_sec = {"title": "人員基準チェック", "break": True, "blocks": [{"p": "対象月の勤務実績から職種ごとの常勤換算数(または従事者数)を出し、制度マスタ「人員基準」と比べて充足/不足を判定する。"},
    {"img": IMG + "16_人員基準チェック.png", "cap": "人員基準チェック", "desc": "事業所×基準ごとに必要数と実績、判定を表示する。不足の行は赤色の背景で表示する。"},
    {"items": [("対象月", "年月を選ぶ(既定は前月)。変えると判定し直す。"), ("判定", "判定し直す。"), ("給与連携CSV", "職員別の月間勤務日数・勤務時間(給与連携_勤務時間_yyyyMM)を CSV に出力する。"),
               ("一覧の列", "事業所、サービス種類、実利用者数、職種、判定方法(常勤換算/員数)、必要数、実績、判定(充足/不足)、根拠。")], "head": "画面要素"},
    {"note": "常勤換算 = 勤務延時間 ÷(常勤の週所定時間 × 暦日数 ÷ 7)で小数点第 2 位以下切捨て。必要数は「最低人数」と「利用者◯人またはその端数を増すごとに 1」の大きい方。通所介護の時間帯配置・夜勤配置などは簡略化しているため勤務表で別途確認する(画面の説明文による)。"}]}
C.append(grp_chapter("職員・人員基準", ["shift", "staff"], "勤務実績・人員基準チェック・職員の 3 画面。勤務実績は常勤換算と給与連携 CSV の元データになる。", extra=[(1, staffing_sec)]))

retention_sec = {"title": "記録の保存期限", "break": True, "blocks": [{"p": "契約が終了し、指定権者の基準条例による保存期間を過ぎた記録(廃棄検討の対象)を一覧表示する。保存年数・起算日は制度マスタ「記録保存ルール(指定権者別)」で設定する。"},
    {"img": IMG + "28_記録の保存期限.png", "cap": "記録の保存期限", "desc": "保存期限を過ぎた契約の一覧。サンプルデータでは該当が無い場合、一覧は空になる。"},
    {"items": [("再読込", "一覧を読み直す。"), ("CSV出力", "一覧を CSV(保存期限到来)に出力する。"), ("一覧の列", "利用者コード、氏名、事業所、指定権者、適用ルール、契約終了日、保存期間、保存期限。")], "head": "画面要素"}]}
law_sec = {"title": "法令・基準の根拠一覧", "break": True, "blocks": [{"p": "本システムの判定・計算が前提にしている法令・告示・通知・条例の要点を 22 分野で一覧表示する(画面の説明では 2026 年 10 月時点で確認)。行をダブルクリックすると出典の Web ページを既定のブラウザーで開く。"},
    {"img": IMG + "30_法令_基準の根拠一覧.png", "cap": "法令・基準の根拠一覧", "desc": "分野、ルール、根拠、システムでの扱い、出典の 5 列。出典列は青字で、ダブルクリックで開く。"},
    {"p": "分野: 指定・更新、要介護認定、区分支給限度基準額、地域区分、介護報酬、処遇改善加算、利用者負担、請求、重要事項説明、計画、モニタリング、記録の保存、事故報告、虐待防止、身体的拘束等、感染症対策、業務継続計画、人員基準、認知症介護基礎研修、LIFE、個人情報、安全管理。"}]}
C.append(grp_chapter("マスタ・管理", ["office", "audit"], "事業所、記録の保存期限、操作ログ(管理者のみ)、法令・基準の根拠一覧の 4 画面。",
                     extra=[(2, retention_sec), (4, law_sec)]))
for s in C[-1]["sections"]:
    if s["title"] == "操作ログ":
        s["blocks"].insert(1, {"note": "操作ログは追記のみで、DB のトリガーにより変更・削除はできない。記録する操作: ログイン/ログイン失敗/ログアウト、閲覧(個人情報を含む画面の一覧・1 件参照)、登録、更新、削除、出力(CSV)、計算(請求)、パスワード設定。"})

C.append(grp_chapter("制度マスタ", ["servicetype", "treatmentrate", "servicecode", "carelevel", "areaprice", "staffingrule", "compliancerule", "retentionrule", "setting"],
    "介護報酬・運営基準などの制度値を保持する 9 画面。初回起動時に令和 6 年度改定ベースの値(処遇改善加算は令和 8 年 6 月の期中改定を含む)を投入し、以後は改定や自治体の条例に合わせて管理者が画面から更新する。既存行は起動時に上書きしない。"))
for s in C[-1]["sections"]:
    if s["title"] == "サービスコード(単位数表)":
        s["blocks"].append({"note": "撮影時、この画面の入力ダイアログ(新規)は「Column 'Value' does not allow nulls.」の例外で開けなかった(要介護度の候補リストに「(なし)」行を追加する処理で発生)。このため入力ダイアログの画像は載せていない。入力項目はソースの定義による。"})
    if s["title"] == "システム設定":
        s["blocks"].append({"table": {"head": ["キー", "初期値", "説明"], "widths": ["44mm", "30mm", ""], "rows": [
            ["CertWarnDays", "60", "要介護認定の有効期間満了を何日前から警告するか"], ["PlanWarnDays", "30", "計画期間の終了を何日前から警告するか"],
            ["IncidentFirstReportDays", "5", "事故の市町村への第一報の期限(日)"], ["DesignationWarnMonths", "6", "事業所指定の有効期間満了を何か月前から警告するか"],
            ["LifeIntervalMonths", "3", "LIFE へのデータ提出間隔(月)"], ["CompanyName", "サンプルケア株式会社", "法人名(帳票・CSV のヘッダー用と説明されているが、コード中で参照する箇所は確認できない)"]]}})

C.append({"title": "出力物・メッセージ", "sections": [
    {"title": "CSV 出力", "blocks": [{"p": "CSV は UTF-8(BOM 付き)で、出力フォルダー(appsettings.json の ExportFolder、空なら実行フォルダーの export)に「名前_yyyyMMdd_HHmmss.csv」で保存する。日付は yyyy/MM/dd、時刻を含む値は yyyy/MM/dd HH:mm。出力は操作ログに行数とパスを記録する。"},
        {"table": {"head": ["出力名", "画面", "内容"], "widths": ["40mm", "40mm", ""], "rows": [
            ["(各一覧の画面名)", "各一覧画面", "表示中(絞り込み後)の一覧"], ["法令点検結果", "ダッシュボード", "点検結果(分野の絞り込み後)"],
            ["請求明細_yyyyMM", "月次請求", "利用者×事業所の請求明細"], ["会計連携_売上_yyyyMM", "月次請求", "事業所別の利用者数・費用総額・国保連請求額・利用者負担額・限度超過負担額・売上合計"],
            ["給与連携_勤務時間_yyyyMM", "人員基準チェック", "職員別の勤務日数・勤務時間"], ["保存期限到来", "記録の保存期限", "保存期限を過ぎた契約"]]}}]},
    {"title": "主なメッセージと対処", "blocks": [{"table": {"head": ["メッセージ", "原因と対処"], "widths": ["70mm", ""], "rows": [
        ["データベースを準備できませんでした。…", "SQL Server が停止している、または接続文字列が誤っている。SQL Server(SQLEXPRESS)を起動し、appsettings.json を確認する。"],
        ["ログインIDまたはパスワードが違います。", "入力を確認する。5 回続けると 15 分ロックされる。"], ["ロック中です。HH:mm 以降に再度お試しください。", "表示の時刻まで待つか、管理者がパスワード設定でロックを解除する。"],
        ["「◯◯」は必須です。/ ◯文字以内で入力してください。", "入力ダイアログの該当項目を入力・修正する。"], ["同じコード・番号のデータが既に登録されています。", "コード・番号が重複している。別の値にする。"],
        ["他のデータから参照されているため削除できません。…", "記録類は削除せず、終了日・状態で管理する。"], ["一覧を読み込めませんでした。", "DB 接続を確認し「再読込」する。"],
        ["計算できませんでした。", "提供記録・マスタの内容を確認する(地域区分単価・区分支給限度基準額が無い等)。"], ["CSV出力に失敗しました。", "出力フォルダーの書き込み権限・空き容量を確認する。"],
        ["操作ログは変更・削除できません。", "DB のトリガーによる拒否(仕様)。"]]}}]},
]})

C.append({"title": "権限別の操作一覧", "appendix": True, "sections": [
    {"title": "画面ごとの編集権限", "blocks": [{"table": {"head": ["画面", "編集に必要な権限", "新規", "更新", "削除"], "widths": ["60mm", "34mm", "16mm", "16mm", "16mm"], "rows":
        [[ents[k]["title"], ents[k]["role"] + "以上", "○" if ents[k]["AllowInsert"] else "―", "○" if ents[k]["AllowUpdate"] else "―", "○" if ents[k]["AllowDelete"] else "―"] for grp, keys in menu_order for k in keys if k in ents]
        + [["月次請求(請求計算)", "事務以上", "", "", ""], ["月次請求(確定・確定取消・請求済)", "事業所長以上", "", "", ""], ["職員のパスワード設定", "管理者", "", "", ""]]}},
     {"p": "操作ログ画面はメニュー自体が管理者にだけ表示される。"}]},
]})
json.dump(fs, open(os.path.join(OUT, "機能説明書.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)

# ============================== システム仕様書 ==============================
ss = {"system": SYS, "doc": "システム仕様書", "subtitle": SUB, "out": "../システム仕様書.pdf", "cover": COVER, "chapters": []}
S = ss["chapters"]
S.append({"title": "システム概要", "sections": [
    {"title": "目的と対象業務", "blocks": [{"p": "介護保険事業(居宅・通所・施設・居住系)の運営に必要な、利用者管理・計画・記録・月次請求・法令/運営基準の点検を 1 つのデスクトップアプリで行う。サンプルデータは東京都世田谷区に 5 事業所(訪問介護・通所介護・居宅介護支援・介護老人福祉施設・認知症対応型共同生活介護)を持つ架空の法人を想定する。"}]},
    {"title": "利用者", "blocks": [{"table": {"head": ["権限", "想定する利用者"], "widths": ["30mm", ""], "rows": [["管理者", "システム管理者・本部"], ["事業所長", "事業所の管理者"], ["職員", "介護職員・介護支援専門員など記録を行う職員"], ["事務", "請求・マスタを扱う事務職員"]]}}]},
    {"title": "範囲と対象外", "blocks": [{"items": [("範囲", "利用者・契約、計画・モニタリング・提供記録・LIFE、月次請求計算と CSV、事故・苦情・身体拘束、委員会・研修・指針、職員・勤務・人員基準、制度マスタ、法令点検、操作ログ。"),
        ("対象外", "国保連への伝送(国保連伝送ソフト等で行う前提)、公費・社会福祉法人減免などを含む正式な請求明細書の作成、帳票印刷、二要素認証、他システムとの API 連携(会計・給与とは CSV で連携)。"),
        ("前提", "サービス項目コードは本システム内の識別用で、国保連伝送用の正式コード表とは突合していない(RegulatoryData の注記)。単位数表・加算率は主要なものの抜粋。")], "head": "区分"}]},
]})
S.append({"title": "システム構成", "sections": [
    {"title": "構成図", "blocks": [{"diagram": """<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 760 260' width='100%' font-family='Meiryo UI, sans-serif' font-size='12'>
<defs><marker id='b' markerWidth='8' markerHeight='8' refX='7' refY='4' orient='auto'><path d='M0,0 L8,4 L0,8 z' fill='#52606d'/></marker></defs>
<rect x='10' y='20' width='470' height='220' rx='8' fill='#f7faf9' stroke='#1b7a5a'/><text x='20' y='40' font-weight='bold'>Windows PC(CareErp.App.exe / .NET 10)</text>
<rect x='30' y='55' width='200' height='170' rx='6' fill='#e4f2ed' stroke='#1b7a5a'/><text x='130' y='75' text-anchor='middle' font-weight='bold'>CareErp.App(WinForms)</text>
<text x='42' y='98'>LoginForm / MainForm</text><text x='42' y='118'>EntityListView / EditDialog</text><text x='42' y='138'>DashboardView / BillingView</text><text x='42' y='158'>StaffingView / RetentionView</text><text x='42' y='178'>LawView / PasswordDialog</text><text x='42' y='198'>ScreenShots(--shots)</text>
<rect x='255' y='55' width='205' height='170' rx='6' fill='#e4f2ed' stroke='#1b7a5a'/><text x='357' y='75' text-anchor='middle' font-weight='bold'>CareErp.Core</text>
<text x='267' y='98'>Meta: EntityDef / Entities</text><text x='267' y='118'>EntityRepository</text><text x='267' y='138'>Services: Auth / Audit / Billing</text><text x='267' y='158'>Staffing / Compliance</text><text x='267' y='178'>Data: Db / DbInitializer</text><text x='267' y='198'>Schema.sql(埋め込み)</text>
<rect x='540' y='55' width='200' height='90' rx='6' fill='#eef3fb' stroke='#1e5aa8'/><text x='640' y='80' text-anchor='middle' font-weight='bold'>SQL Server</text><text x='640' y='102' text-anchor='middle'>.\\SQLEXPRESS</text><text x='640' y='122' text-anchor='middle'>CareErpDb(26 テーブル)</text>
<rect x='540' y='165' width='200' height='60' rx='6' fill='#fff8e1' stroke='#d9a400'/><text x='640' y='190' text-anchor='middle'>CSV(export フォルダー)</text><text x='640' y='210' text-anchor='middle'>→ 会計・給与システム</text>
<line x1='230' y1='140' x2='253' y2='140' stroke='#52606d' marker-end='url(#b)'/><line x1='460' y1='100' x2='538' y2='100' stroke='#52606d' marker-end='url(#b)'/><text x='470' y='92' font-size='10'>ADO.NET</text>
<line x1='460' y1='195' x2='538' y2='195' stroke='#52606d' marker-end='url(#b)'/>
</svg>""", "cap": "システム構成", "desc": "画面層(CareErp.App)が業務・データ層(CareErp.Core)を呼び、Microsoft.Data.SqlClient で SQL Server に接続する。外部システムとは CSV ファイルで連携する。"}]},
    {"title": "技術スタック", "blocks": [{"table": {"head": ["区分", "採用技術・版"], "widths": ["40mm", ""], "rows": [
        ["言語・実行環境", "C#、.NET 10(net10.0-windows)、ImplicitUsings / Nullable 有効"], ["画面", "Windows フォーム(UseWindowsForms)、既定フォント Meiryo UI 9pt、PerMonitorV2"],
        ["データアクセス", "Microsoft.Data.SqlClient 7.0.2(ADO.NET の薄いラッパー Db クラス。ORM は使わない)"], ["依存の上書き", "System.Security.Cryptography.Pkcs 10.0.13(推移的依存の脆弱性対策)"],
        ["データベース", "SQL Server(Express)。スキーマは Schema.sql を埋め込みリソースとして起動時に実行"], ["テスト", "xUnit 2.9.3、Microsoft.NET.Test.Sdk 17.14.1、xunit.runner.visualstudio 3.1.4"],
        ["アプリ版数", "1.0.0(CareErp.App.csproj の Version)"]]}}]},
    {"title": "ソリューション・フォルダー構成", "blocks": [{"code": """care-kikan-system/
├─ CareErp.slnx                 ソリューション
├─ README.md
├─ src/
│  ├─ CareErp.Core/             ドメイン・データアクセス(クラスライブラリ)
│  │  ├─ Data/                  AppSettings, Db, DbInitializer, RegulatoryData, SampleData, Schema.sql
│  │  ├─ Meta/                  EntityDef(項目定義), Entities(25 画面の定義), EntityRepository
│  │  └─ Services/              Auth, Audit, Billing(Calculator/Service), Staffing(Calculator/Service),
│  │                            Compliance, TreatmentRates, Validators, PasswordHasher, Session
│  └─ CareErp.App/              WinForms 画面(WinExe)
│     ├─ Program.cs, AppServices.cs, Ui.cs, ScreenShots.cs, app.ico
│     └─ Forms/                 LoginForm(+PasswordDialog), MainForm, EntityListView, EditDialog, Views
├─ tests/CareErp.Tests/         CalculatorTests, DatabaseTests
├─ shots/                       画面キャプチャ(2026-10-05 撮影)
└─ publish/                     Release 発行物(リポジトリには含めない)"""}]},
]})
func = [("F-01", "ログイン認証", "LoginForm / AuthService.Login", "ログイン ID・パスワード", "PBKDF2 照合、失敗回数の加算、5 回で 15 分ロック、退職者拒否、セッション設定", "成功でメイン画面。操作ログ"),
        ("F-02", "パスワード変更・設定", "PasswordDialog / AuthService", "現在・新パスワード", "ポリシー検査(8 文字以上・英字と数字)、ハッシュ保存、ロック解除", "操作ログ「パスワード設定」"),
        ("F-03", "法令点検", "DashboardView / ComplianceService.Check", "今日の日付・設定値", "13 分野の期限・義務を判定し区分・期限順に並べる", "一覧・タイル・CSV"),
        ("F-04", "汎用一覧", "EntityListView / EntityRepository.List", "EntityDef.ListSql", "一覧取得、被保険者番号の伏字、絞り込み、個人情報画面は閲覧ログ", "一覧・CSV"),
        ("F-05", "汎用登録・更新", "EditDialog / EntityRepository.Save", "入力値", "BeforeSave で補完 → 必須・桁数・選択肢 → 業務ルール(Errors/Warnings)→ トランザクションで INSERT/UPDATE", "保存・操作ログ(先頭 3 項目の要約)"),
        ("F-06", "削除", "EntityListView / EntityRepository.Delete", "選択行", "確認後 DELETE。参照制約違反(547)は理由を表示", "操作ログ"),
        ("F-07", "請求計算", "BillingView / BillingService.Calculate", "提供月", "実績を集計し BillingCalculator で計算、計算済の行を置き換え(確定・請求済は保護)", "T_Billing・操作ログ「計算」"),
        ("F-08", "請求状態変更", "BillingService.SetStatus", "提供月・遷移元/先", "計算済→確定、確定→計算済、確定→請求済", "件数のお知らせ・操作ログ"),
        ("F-09", "会計連携・明細 CSV", "BillingService.List / AccountingSummary", "提供月", "明細・事業所別集計", "CSV"),
        ("F-10", "人員基準判定", "StaffingView / StaffingService.Check", "対象月", "勤務実績から常勤換算・員数を算出し規則と比較", "一覧"),
        ("F-11", "給与連携 CSV", "StaffingService.PayrollExport", "対象月", "職員別の勤務日数・時間", "CSV"),
        ("F-12", "保存期限判定", "RetentionView / ComplianceService.RetentionExpired", "今日の日付", "指定権者別ルール(無ければ (既定))で保存期限を計算", "一覧・CSV"),
        ("F-13", "法令根拠の参照", "LawView", "―", "22 項目を表示、ダブルクリックで出典 URL を開く", "既定ブラウザー"),
        ("F-14", "DB 初期化", "DbInitializer.EnsureDatabase", "接続文字列", "DB 作成、AUTO_CLOSE OFF、スキーマ実行、制度マスタ投入(既存は上書きしない)、サンプル投入(事業所 0 件時)、初期管理者作成", "CareErpDb"),
        ("F-15", "操作ログ", "AuditService.Write", "操作・対象・キー・内容", "T_AuditLog に追記(失敗しても業務は止めない)", "T_AuditLog"),
        ("F-16", "画面撮影", "ScreenShots.Run(--shots)", "出力フォルダー", "admin でログインし全画面と代表ダイアログを画面外に表示して PNG 保存、請求計算も実行", "PNG・result.txt")]
S.append({"title": "機能仕様", "sections": [
    {"title": "機能一覧", "blocks": [{"table": {"head": ["ID", "機能", "実装", "入力", "処理", "出力"], "widths": ["12mm", "24mm", "38mm", "24mm", "", "28mm"], "rows": [list(x) for x in func]}}]},
    {"title": "汎用一覧・入力の仕組み", "blocks": [{"p": "業務データ 25 種は EntityDef(Entities.cs)にメタデータとして定義し、一覧(EntityListView)と入力(EditDialog)を共通部品で組み立てる。EntityDef は Key・Title・Table・KeyColumn・ListSql・Fields・Group・Description・Sensitive・AllowInsert/Update/Delete・EditRole・Validate・BeforeSave を持つ。"},
        {"p": "FieldDef は Column・Label・Kind(Text/Memo/Int/Decimal/Date/DateTime/Time/Bool/Choice/Lookup)・Required・MaxLength・Choices・LookupSql・Default・Hint・KeyOnInsertOnly・ReadOnly を持ち、Kind ごとにテキストボックス・日付選択・チェックボックス・コンボボックスを生成する。"},
        {"p": "SQL の列名は定義(コード)側の固定値だけを使い、利用者の入力値はすべてパラメーターで渡す。"}]},
    {"title": "業務ごとの入力チェック", "blocks": [{"table": {"head": ["画面", "エラー(保存不可)", "警告(確認のうえ保存)"], "widths": ["34mm", "", "60mm"], "rows":
        [[e["title"], " / ".join(e["errors"]) or "―", " / ".join(e["warnings"]) or "―"] for e in ents.values() if e["errors"] or e["warnings"]]}},
        {"p": "このほか全画面共通で、必須・最大文字数・選択肢外の値をエラーにする。事業所(指定有効期限が空欄なら指定日から 6 年−1 日)、利用者(負担割合証期限が空欄なら次の 7/31)、事故(治療あり以上・虐待疑いは市町村報告対象)は保存前に値を補完する。"}]},
]})
srows = [["SC-00", "ログイン", "Forms/LoginForm.cs: LoginForm", "認証"]]
cls = {"billing": "Forms/Views.cs: BillingView", "staffing": "Forms/Views.cs: StaffingView", "retention": "Forms/Views.cs: RetentionView", "law": "Forms/Views.cs: LawView"}
for sid, name, grp, d in screens[1:]:
    k = next((kk for g, keys in menu_order for kk in keys if (SPECIAL.get(kk, (None,))[0] == name or (kk in ents and ents[kk]["title"] == name))), None)
    if name == "ダッシュボード": srows.append([sid, name, "Forms/Views.cs: DashboardView", "法令点検"]); continue
    srows.append([sid, name, cls.get(k, f"Forms/EntityListView.cs + Entities.{ents[k]['var']}" if k in ents else ""), f"{ents[k]['table']}" if k in ents else d])
srows += [["DL-01", "入力ダイアログ", "Forms/EditDialog.cs: EditDialog", "EntityDef の Fields から生成"], ["DL-02", "パスワード設定", "Forms/LoginForm.cs: PasswordDialog", "requireCurrent で現在パスワード欄の有無を切替"],
          ["―", "メイン画面", "Forms/MainForm.cs: MainForm", "メニュー・ツリー・状態表示・画面キャッシュ"]]
S.append({"title": "画面仕様", "sections": [
    {"title": "画面一覧", "blocks": [{"table": {"head": ["画面 ID", "画面名", "クラス / 定義", "対象・役割"], "widths": ["16mm", "44mm", "64mm", ""], "rows": srows}}]},
    {"title": "画面遷移とメニュー構成", "blocks": [{"p": "Program.Main はログイン画面をモーダルで表示し、成功するとメイン画面を Application.Run で表示する。メイン画面の DialogResult が Retry(ログアウト)ならログを記録してログイン画面に戻る。メイン画面の左ツリーは MainForm の _screens 一覧(キー・分類・表示名・生成関数)から作り、操作ログは管理者の場合だけ追加する。業務画面は初回表示時に生成してキャッシュし、再表示時に一覧・ダッシュボードを再読込する。"}]},
    {"title": "入力項目の検証規則", "blocks": [{"ul": ["必須: 値が null または空白のみならエラー「「項目」は必須です。」", "桁数: MaxLength を超えるとエラー。テキストボックスにも MaxLength を設定する。",
        "整数・数値: 変換できないとエラー「整数で入力してください」「数値で入力してください」(桁区切りのカンマは除去)。", "選択肢: Choices に無い値はエラー。",
        "番号形式: 事業所番号・被保険者番号は数字 10 桁、保険者番号は数字 6 桁(検証番号の算式は確認できなかったため桁数のみ)。",
        "業務ルール: 4.3 節の表のとおり。警告はメッセージボックスで確認する(撮影モードでは確認を省略)。", "一意制約違反(SQL エラー 2627 / 2601)は「同じコード・番号のデータが既に登録されています。」"]}]},
]})
LABELS = {}
for e in ents.values():
    LABELS[e["table"]] = e["labels"]
def colname(t, c, comment):
    lab = LABELS.get(t, {}).get(c, "")
    if lab and comment:
        if comment.startswith(lab.split("(")[0]) or comment.startswith("主キー"): return comment if not comment.startswith("主キー") else comment
        return lab + "。" + comment
    return lab or comment
data_secs = [{"title": "テーブル一覧", "blocks": [{"p": "DB は CareErpDb(既定)。スキーマは Schema.sql(埋め込みリソース)で、すべて「無ければ作る」(IF OBJECT_ID … IS NULL)で書かれており、起動のたびに実行しても壊れない。列の追加は既存テーブルには反映されない。"},
    {"table": {"head": ["No", "テーブル", "名称", "列数", "説明"], "widths": ["10mm", "36mm", "46mm", "12mm", ""], "rows":
        [[i, t, TABLE_JP[t], len([c for c in cols if c[0] != "(制約)"]), tc] for i, (t, tc, cols) in enumerate(tables, 1)]}}]}]
for t, tc, cols in tables:
    data_secs.append({"title": f"{t}({TABLE_JP[t]})", "blocks": ([{"p": tc}] if tc else []) + [{"table": {"head": ["列名", "型", "NULL", "キー・既定", "項目名・説明"], "widths": ["34mm", "30mm", "13mm", "32mm", ""],
                      "rows": [[c[0], c[1], c[2], c[3], colname(t, c[0], c[4])] for c in cols]}}]})
data_secs.append({"title": "索引・トリガー・関連", "blocks": [{"table": {"head": ["種類", "名前", "定義"], "widths": ["22mm", "46mm", ""], "rows": [
    ["索引(一意・フィルター)", "UX_M_Staff_LoginId", "M_Staff(LoginId) WHERE LoginId IS NOT NULL"], ["索引", "IX_T_ServiceRecord_Month", "T_ServiceRecord(ServiceDate, ClientId)"],
    ["索引", "IX_T_AuditLog_At", "T_AuditLog(LoggedAt)"], ["トリガー", "TR_T_AuditLog_ReadOnly", "T_AuditLog の INSTEAD OF UPDATE, DELETE で「操作ログは変更・削除できません。」を RAISERROR"]]}},
    {"h3": "外部キー(主な関連)"},
    {"table": {"head": ["子テーブル.列", "親テーブル"], "widths": ["70mm", ""], "rows": [[f"{t}.{c[0]}", c[3].split("FK→")[1].split(" ")[0]] for t, tc, cols in tables for c in cols if "FK→" in c[3]]}},
    {"p": "事業所(M_Office)と利用者(T_Client)を中心に、計画・記録・リスク管理・運営基準の各テーブルが参照する。T_Billing は(ServiceMonth, ClientId, OfficeId)で一意。ON DELETE の指定は無く、参照されている行は削除できない。"}]})
data_secs.append({"title": "ファイル", "blocks": [{"table": {"head": ["ファイル", "形式", "内容"], "widths": ["40mm", "24mm", ""], "rows": [
    ["appsettings.json", "JSON", "実行フォルダー。ConnectionString(既定 Server=.\\SQLEXPRESS;Database=CareErpDb;Integrated Security=True;…)、ExportFolder(空なら export)。無い・壊れている場合は既定値で作り直す"],
    ["export/*.csv", "CSV(UTF-8 BOM)", "各画面の CSV 出力。1 行目は列名、値にカンマ・引用符・改行を含む場合は二重引用符で囲む"],
    ["--shots 出力", "PNG / TXT", "画面ごとの PNG と result.txt(画面ごとの OK/NG と件数)"]]}}]})
S.append({"title": "データ仕様", "sections": data_secs})
S.append({"title": "外部インターフェース", "sections": [
    {"title": "コマンドライン引数", "blocks": [{"table": {"head": ["引数", "動作"], "widths": ["40mm", ""], "rows": [["(なし)", "通常起動(ログイン画面)"],
        ["--shots [フォルダー]", "動作確認用。admin でログインして全画面と代表的な入力ダイアログを画面外に表示し PNG で保存して終了する。フォルダー省略時は実行フォルダーの shots。終了コード 0=成功、2=ログイン失敗、3=一部失敗。月次請求は請求計算を実行する(DB を更新する)ため、本番 DB では使わないこと"]]}}]},
    {"title": "外部システム・サービス", "blocks": [{"items": [("SQL Server", "Microsoft.Data.SqlClient で接続(Windows 認証、Encrypt=False、TrustServerCertificate=True が既定)。"),
        ("会計システム", "会計連携 CSV(事業所別売上)。ファイル連携のみ。"), ("給与システム", "給与連携 CSV(職員別勤務時間)。ファイル連携のみ。"),
        ("国保連", "連携しない(伝送ソフト等で行う前提)。請求締切日のみ表示。"), ("Web(出典)", "法令・基準の根拠一覧で行をダブルクリックしたとき、https で始まる出典 URL を既定ブラウザーで開く。"),
        ("エクスプローラー", "CSV 出力後・ヘルプメニューから出力フォルダーを開く。")], "head": "接続先"}]},
]})
S.append({"title": "処理仕様", "sections": [
    {"title": "月次請求計算", "blocks": [{"p": "BillingService.Calculate(yyyyMM) は、提供月の T_ServiceRecord を単位数表・事業所・サービス種類・地域区分単価・利用者・区分支給限度と結合して読み、利用者ごとに BillingCalculator.Calculate へ渡す。"},
        {"code": """単位数        = M_ServiceCode.Units × T_ServiceRecord.Quantity
限度超過単位  = max(0, Σ限度対象単位 − 限度単位)  … 提供日の新しい実績から順に割当て、事業所ごとに集計
処遇改善単位  = round((事業所の実績単位 − 限度超過単位) × 加算率, 四捨五入)
保険対象単位  = 実績単位 − 限度超過単位 + 処遇改善単位
費用総額      = floor(保険対象単位 × 単価)
保険請求額    = floor(費用総額 × (CopayApplies ? (10 − 負担割合)/10 : 1))
利用者負担    = 費用総額 − 保険請求額
限度超過負担  = floor(限度超過単位 × 単価)"""},
        {"ul": ["1 トランザクションで、当月の状態「計算済」の行を削除してから INSERT する。状態が「計算済」以外(確定・請求済)の利用者×事業所はスキップして件数を返す。", "負担割合が 1〜3 以外なら例外。",
                "請求締切 = 提供月 1 日 + 1 か月 + 9 日(翌月 10 日、暦日)。"]}]},
    {"title": "処遇改善加算率の選択", "blocks": [{"p": "TreatmentRates.Find は、サービス種類が一致し適用開始月がサービス提供月以前の率のうち、届出区分 → 区分末尾のイ/ロを除いた区分 → 「一律」の順に探し、最新の適用開始月の率を使う(令和 8 年 5 月以前に「Ⅰロ」の事業所を計算すると「Ⅰ」の率)。届出区分「なし」は 0。IsCurrent は届出区分が当月時点の最新率表にあるかを判定し、ダッシュボードの警告に使う。"}]},
    {"title": "人員基準(常勤換算)", "blocks": [{"code": """常勤換算 = floor(勤務延時間 ÷ (常勤の週所定時間 × 暦日数 ÷ 7) × 10) ÷ 10
必要数   = max(最低人数, ceil(実利用者数 ÷ 利用者◯人に1人))
員数     = 当月その職種で勤務実績のある職員の実人数
職種一致 = 規則の職種を「+」で分割したいずれかに一致"""}, {"p": "実利用者数は当月にその事業所で提供記録がある利用者の数。稼働中(IsActive=1)の事業所だけを判定する。"}]},
    {"title": "法令点検の判定", "blocks": [{"p": "ComplianceService.Check は、要介護認定・負担割合証、計画、モニタリング、事故・虐待、身体的拘束、委員会・研修・訓練(M_ComplianceRule の間隔、最終実施が無ければ指定日起算)、指針、指定更新・処遇改善区分・資格・認知症基礎研修、LIFE、人員基準(前月)の順に判定し、区分(期限超過 → 要対応 → 注意)、期限の昇順で返す。判定日数は M_Setting(CertWarnDays・PlanWarnDays・IncidentFirstReportDays・DesignationWarnMonths・LifeIntervalMonths)から読み、値が無い・数値でない場合は既定値を使う。"}]},
    {"title": "記録の保存期限", "blocks": [{"p": "契約終了日のある契約について、事業所の指定権者と同名の M_RetentionRule(無ければ「(既定)」)の年数・起算日で保存期限 = 起算日 + 年数 を求め、今日より前のものを返す。起算日が「サービス提供日」のルールは、その契約の最後の提供日(無ければ契約終了日)を起算日とする。"}]},
    {"title": "被保険者区分・各種期限", "blocks": [{"items": [("被保険者区分", "65 歳到達日(誕生日の前日)以降は第 1 号、40 歳到達日以降は第 2 号、それ未満は対象外(利用者登録でエラー)。"),
        ("指定有効期限", "指定日 + 6 年 − 1 日。"), ("負担割合証の期限", "8 月以降なら翌年 7/31、7 月以前ならその年の 7/31。"), ("認定有効期間", "開始月から終了月までが 48 か月を超えるとエラー。")], "head": "規則"}]},
]})
S.append({"title": "非機能", "sections": [
    {"title": "セキュリティ", "blocks": [{"items": [("認証", "ログイン ID とパスワード。5 回連続失敗で 15 分ロック(失敗回数は 0 に戻す)、退職日経過者は拒否。"),
        ("パスワード保存", "PBKDF2(SHA-256、210,000 回、ソルト 16 バイト、32 バイト)を「反復回数.salt.hash」(Base64)で保存。照合は FixedTimeEquals。ポリシーは 8 文字以上・英字と数字を含む。"),
        ("権限", "管理者 3 / 事業所長 2 / 職員・事務 1 の強さで判定(Roles.AtLeast)。画面ごとの EditRole 未満は閲覧のみ。"),
        ("個人情報", "Sensitive の画面は一覧表示・1 件参照も操作ログに記録。事業所長未満は被保険者番号を下 4 桁以外伏字。監査ログの要約は先頭 3 項目のみ(メモ項目は除く)。"),
        ("改ざん防止", "T_AuditLog はトリガーで更新・削除を拒否(追記のみ)。"), ("SQL インジェクション", "Db クラスで常にパラメーター化。列名・テーブル名はコード定義の固定値。"),
        ("未実装", "二要素認証(法令根拠一覧で「未実装」と明記)、通信の暗号化(接続文字列の既定は Encrypt=False)。")], "head": "観点"}]},
    {"title": "ログ・エラー処理", "blocks": [{"ul": ["操作ログ(T_AuditLog)にログイン ID・操作・対象・キー・内容(1000 文字まで)・端末名を記録する。書き込みに失敗しても業務処理は止めない。",
        "画面の例外はメッセージボックス(エラー)で表示する。DB 接続できない起動時は「起動エラー」を表示して終了コード 1 で終える。", "操作ログ画面は直近 5,000 件を表示する。"]}]},
    {"title": "性能・可用性", "blocks": [{"ul": ["SQL のコマンドタイムアウトは 120 秒。", "SQL Server Express が新規 DB を AUTO_CLOSE ON で作ると起動が遅れるため、起動時に AUTO_CLOSE OFF にする。",
        "サービス提供記録の一覧は直近 3 か月、勤務実績は直近 2 か月に絞って表示する。", "単一 PC・単一 DB での利用を想定し、冗長化の仕組みは持たない。"]}]},
]})
S.append({"title": "設定", "sections": [
    {"title": "appsettings.json", "blocks": [{"table": {"head": ["キー", "既定値", "説明"], "widths": ["36mm", "70mm", ""], "rows": [
        ["ConnectionString", "Server=.\\SQLEXPRESS;Database=CareErpDb;Integrated Security=True;TrustServerCertificate=True;Encrypt=False;", "SQL Server の接続文字列(Windows 認証。資格情報は含まない)"],
        ["ExportFolder", "(空)", "CSV の出力先。空なら実行フォルダーの export"]]}}]},
    {"title": "DB 上の設定(M_Setting)", "blocks": [{"table": {"head": ["キー", "初期値", "説明"], "widths": ["44mm", "30mm", ""], "rows": [
        ["CertWarnDays", "60", "認定満了の警告日数"], ["PlanWarnDays", "30", "計画期間終了の警告日数"], ["IncidentFirstReportDays", "5", "事故の第一報の期限(日)"],
        ["DesignationWarnMonths", "6", "指定満了の警告月数"], ["LifeIntervalMonths", "3", "LIFE 提出間隔(月)"], ["CompanyName", "サンプルケア株式会社", "法人名(コード中で参照箇所は確認できない)"]]}}]},
    {"title": "制度マスタの初期値", "blocks": [{"table": {"head": ["マスタ", "件数", "内容"], "widths": ["40mm", "14mm", ""], "rows": [
        ["サービス種類", "10", "11 訪問介護、13 訪問看護、15 通所介護、21 短期入所生活介護、32 認知症対応型共同生活介護、33 特定施設、43 居宅介護支援、51 介護福祉施設、73 小規模多機能、78 地域密着型通所介護"],
        ["処遇改善加算率", "82", "202406〜 Ⅰ〜Ⅳ、202606〜 Ⅰイ/Ⅰロ/Ⅱイ/Ⅱロ/Ⅲ/Ⅳ、訪問看護 1.8%・居宅介護支援 2.1%(一律)"],
        ["サービスコード", "27", "訪問介護 6、通所介護 6、居宅介護支援 5、介護福祉施設 5、認知症GH 5(抜粋)"], ["区分支給限度基準額", "8", "事業対象者・要支援1 5,032 〜 要介護5 36,217 単位"],
        ["地域区分単価", "24", "1〜7 級地・その他 × 人件費割合 70/55/45%(10.00〜11.40 円)"], ["人員基準", "12", "訪問介護・通所介護・居宅介護支援・介護福祉施設・認知症GH の主要職種(簡略版)"],
        ["運営基準ルール", "23", "虐待防止・身体拘束適正化・感染対策・BCP・事故防止・ハラスメントの委員会/研修/訓練/指針"],
        ["記録保存ルール", "6", "(既定)5 年、国基準 2 年、東京都 2 年(契約終了日)、横浜市 5 年、大阪市 5 年(サービス提供日)、川崎市 5 年"]]}},
        {"p": "人員基準は M_StaffingRule が 0 件のときだけ投入し、ほかのマスタはキー単位で無い行だけを追加する。件数は撮影用 DB の一覧件数で確認した。"}]},
]})
S.append({"title": "ビルド・配置・運用", "sections": [
    {"title": "ビルドと起動", "blocks": [{"ul": ["CareErp.slnx を Visual Studio で開くか、dotnet build でビルドする(.NET 10 SDK)。", "Release 発行物は publish フォルダー(リポジトリには含めない)。CareErp.App.exe と appsettings.json を同じフォルダーに置く。",
        "初回起動で DB・スキーマ・制度マスタ・サンプルデータ・初期管理者を自動作成する。", "メモリの記録では、デスクトップショートカット「高齢者ケア事業 基幹システム.lnk」が作成されている。"]}]},
    {"title": "運用・保守", "blocks": [{"ul": ["バックアップ: 本システムにバックアップ機能は無い。SQL Server のバックアップ(CareErpDb)で行う。", "制度改正: 制度マスタを画面から更新する(報酬改定時は旧サービスコードを無効にして新コードを追加)。",
        "スキーマ変更: 既存テーブルへの列追加は自動では行われないため、DB を作り直すか手動で ALTER する。", "記録の廃棄: 「記録の保存期限」の一覧を参考に、個人情報として適切な方法で行う。"]}]},
]})
S.append({"title": "テスト", "sections": [
    {"title": "テストの構成", "blocks": [{"p": "tests/CareErp.Tests(xUnit)に 30 メソッド・36 ケース(Theory の InlineData を含む)。DB を使うテストは CareErpDb_Test を毎回作り直して実行し、EnsureDatabase を 2 回流して冪等性も確かめる。実行は dotnet test。"},
        {"table": {"head": ["クラス", "件数", "主な観点"], "widths": ["40mm", "14mm", ""], "rows": [
            ["BillingCalculatorTests ほか(CalculatorTests.cs)", "17 メソッド / 23 ケース", "限度内の基本計算、処遇改善加算の四捨五入、限度超過の月末側割当て、限度額対象外サービス、負担割合ごとの給付率、範囲外例外、常勤換算の切捨て、必要数、職種の合算、事業所番号、第 1 号被保険者の到達日、指定有効期間、負担割合証期限、パスワードハッシュ、改定前のイ/ロ、居宅介護支援の適用月、旧区分判定"],
            ["DatabaseTests", "13", "制度マスタ投入、全画面の一覧 SQL 実行、入力項目と実テーブル列の一致、請求計算(限度超過・処遇改善・確定保護)、人員基準、ダッシュボード警告、保存期限抽出、利用者の入力チェック、身体拘束の三要件、提供記録の突合、事故の市町村報告と完了条件、操作ログの変更・削除不可、ログイン成功・失敗・ロック"]]}},
        {"p": "画面は --shots による全画面の表示確認(本書作成時の実行結果: 30 画面すべて OK、入力ダイアログ 23 種中 22 種 OK、サービスコードの入力ダイアログのみ NG)。"}]},
]})
S.append({"title": "制約事項・既知の課題", "sections": [
    {"title": "制約事項", "blocks": [{"ul": ["国保連への伝送、公費・社会福祉法人減免、サービスごとの端数処理を含む正式な請求は行わない(国保連伝送ソフトで最終確認する前提)。",
        "人員基準は主要職種の簡略版で、通所介護の時間帯配置・夜勤配置は判定しない。", "サービスコード・加算率は主要なものの抜粋で、正式コード表とは突合していない。",
        "二要素認証は未実装。接続文字列は既定で暗号化なし。", "保険者番号は検証番号を確認せず桁数のみ検査する。", "スキーマ変更は既存 DB に自動反映されない。"]}]},
    {"title": "既知の課題(本書作成時に確認)", "blocks": [{"table": {"head": ["No", "内容", "影響"], "widths": ["10mm", "", "50mm"], "rows": [
        ["1", "制度マスタ「サービスコード(単位数表)」の入力ダイアログを開くと NoNullAllowedException(Column 'Value' does not allow nulls.)になる。任意項目「要介護度」の候補 SQL(SELECT CareLevel, CareLevel …)の 1 列目が NULL 不可の主キーで、「(なし)」行(値 NULL)を追加できないため。--shots の実行結果で確認。", "新規はハンドルされない例外、編集はエラーメッセージとなり、サービスコードを画面から登録・編集できない"],
        ["2", "システム設定の CompanyName は「帳票・CSV のヘッダーに使う」と説明されているが、コード中で読み出す箇所は確認できない。", "設定しても出力に反映されない"]]}}]},
]})
src_files = [("CareErp.Core/Data/AppSettings.cs", "appsettings.json の読み書き、出力フォルダーの解決"), ("CareErp.Core/Data/Db.cs", "ADO.NET ラッパー(パラメーター化、トランザクション)"),
    ("CareErp.Core/Data/DbInitializer.cs", "DB 作成・AUTO_CLOSE OFF・スキーマ実行・制度マスタ/サンプル投入・初期管理者"), ("CareErp.Core/Data/RegulatoryData.cs", "制度マスタの初期値"),
    ("CareErp.Core/Data/SampleData.cs", "動作確認用サンプルデータ(架空)"), ("CareErp.Core/Data/Schema.sql", "スキーマ(26 テーブル・索引・トリガー)"),
    ("CareErp.Core/Meta/EntityDef.cs", "FieldDef / EntityDef / ValidationResult / Roles"), ("CareErp.Core/Meta/Entities.cs", "25 画面の定義と提供記録の突合ルール"),
    ("CareErp.Core/Meta/EntityRepository.cs", "汎用の一覧・読込・検査・保存・削除"), ("CareErp.Core/Services/AuthService.cs", "ログイン・パスワード変更"),
    ("CareErp.Core/Services/AuditService.cs", "操作ログ"), ("CareErp.Core/Services/BillingCalculator.cs", "請求計算(純粋関数)"), ("CareErp.Core/Services/BillingService.cs", "請求計算の DB 処理・CSV 用データ"),
    ("CareErp.Core/Services/ComplianceService.cs", "法令点検・保存期限"), ("CareErp.Core/Services/StaffingCalculator.cs", "常勤換算・必要数"), ("CareErp.Core/Services/StaffingService.cs", "人員基準判定・給与連携"),
    ("CareErp.Core/Services/TreatmentRates.cs", "処遇改善加算率の選択"), ("CareErp.Core/Services/Validators.cs", "番号形式・期限計算"), ("CareErp.Core/Services/PasswordHasher.cs", "PBKDF2"),
    ("CareErp.Core/Services/Session.cs", "ログイン中の利用者"), ("CareErp.App/Program.cs", "エントリポイント(--shots 判定、ログインループ)"), ("CareErp.App/AppServices.cs", "サービスの組み立て・権限判定"),
    ("CareErp.App/Ui.cs", "共通の見た目・グリッド・CSV 出力・伏字"), ("CareErp.App/ScreenShots.cs", "撮影モード"), ("CareErp.App/Forms/LoginForm.cs", "ログイン画面・パスワードダイアログ"),
    ("CareErp.App/Forms/MainForm.cs", "メイン画面"), ("CareErp.App/Forms/EntityListView.cs", "汎用一覧画面"), ("CareErp.App/Forms/EditDialog.cs", "汎用入力ダイアログ"),
    ("CareErp.App/Forms/Views.cs", "ダッシュボード・月次請求・人員基準・保存期限・法令根拠の各画面"), ("tests/CareErp.Tests/CalculatorTests.cs", "計算・形式の単体テスト"), ("tests/CareErp.Tests/DatabaseTests.cs", "DB を使う結合テスト")]
S.append({"title": "ソースファイル一覧", "appendix": True, "sections": [{"title": "ファイルと役割", "blocks": [{"table": {"head": ["ファイル(src/ 配下、tests は相対)", "役割"], "widths": ["80mm", ""], "rows": [list(x) for x in src_files]}}]}]})
json.dump(ss, open(os.path.join(OUT, "システム仕様書.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
for k in ["office","areaprice","client"]: print(ents[k]["cols"])
print("ok", len(tables), len(ents), len(screens))
for e in ents.values(): print(e["key"], len(e["fields"]), len(e["cols"]), len(e["errors"]), len(e["warnings"]))
