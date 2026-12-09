using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Drawing.Text;
using System.Globalization;
using System.Text;

namespace UnifiedLabels
{
    /// <summary>
    /// 大きな名前だけのラベル（デザイン 200×100mm 横、用紙 100×200mm 縦、TSC TTP-247）。
    /// layout が BigName のときだけ使う。文字の大きさ・用紙・プリンター・向きはここで固定する。
    /// フォント名だけ LabelSpec.Family（ネーム情報の「フォント」列）を使い、空なら MS Gothic。
    /// </summary>
    public static class BigNameLabel
    {
        public const string LayoutName = "BigName";
        public const string PrinterName = "TSC TTP-247";
        /// <summary>デザインの大きさ（横長）。</summary>
        public const float LabelWidthMm = 200f, LabelHeightMm = 100f;
        /// <summary>ドライバーの用紙（縦）。</summary>
        public const float PaperWidthMm = 100f, PaperHeightMm = 200f;
        /// <summary>画面の「MS ゴシック」。固定幅。MS PGothic ではない。</summary>
        public const string FontFamily = "MS Gothic";
        public const int PersonMaxLength = 10;
        /// <summary>印刷時の回し方。既存の大ネームと同じ向き。実機で逆さなら、この値だけ 90f に変える。</summary>
        public const float RotateDegrees = -90f;

        const int PaperWidthHundredths = 394, PaperHeightHundredths = 787, PaperTolerance = 4;
        const float WidthLimitMm = 198.1f;
        const float WideBoxMm = 2000f;
        const float TwoOrMorePt = 225.5f, SinglePt = 264f;
        /// <summary>半角スペースで分けたとき、かたまりと次のかたまりの間（mm）。どこでも同じ幅。</summary>
        const float PartGapMm = 20f;
        /// <summary>半角スペースで分けたときの文字サイズ（pt）。文字数はスペースを除いた数。6文字以上は SpacedPt6。太字にはしない。</summary>
        const float SpacedPt2 = 225.5f, SpacedPt3 = 216f, SpacedPt4 = 178f, SpacedPt5 = 133f, SpacedPt6 = 130f;
        /// <summary>半角カタカナが1文字でも入っているとき、1行の文字サイズ（pt）。スペースは残し、太字にはしない。</summary>
        const float HalfwidthKatakanaPt = 150f;
        /// <summary>かっこ付きのときの文字サイズ（pt）。文字数はかっことスペースを除いた数。3文字以下は ParenPt3、5文字以上は ParenPt5。太字にはしない。</summary>
        const float ParenPt3 = 194f, ParenPt4 = 167f, ParenPt5 = 130f;
        /// <summary>スペースもかっこもないときの文字サイズ（pt）。3・4文字は TwoOrMorePt。7文字以上は PlainPt7。1文字と2文字は別。</summary>
        const float PlainPt5 = 180f, PlainPt6 = 150f, PlainPt7 = 130f;

        public static bool IsBig(LabelSpec s) { return s != null && s.Layout == LayoutName; }

        /// <summary>完全一致（大文字小文字は区別しない）を先に、なければ名前に TTP-247 を含む最初の1つ。</summary>
        public static string FindPrinter()
        {
            string partial = null;
            foreach(string name in PrinterSettings.InstalledPrinters) {
                if(string.Equals(name, PrinterName, StringComparison.OrdinalIgnoreCase)) return name;
                if(partial == null && name.IndexOf("TTP-247", StringComparison.OrdinalIgnoreCase) >= 0) partial = name;
            }
            return partial;
        }

        /// <summary>寸法が合う用紙、なければ名前が USER で始まる用紙、それもなければ名前に 100 と 200 がある用紙。</summary>
        public static PaperSize ChoosePaper(System.Collections.IEnumerable available)
        {
            if(available == null) return null;
            PaperSize user = null, named = null;
            foreach(object item in available) {
                PaperSize paper = item as PaperSize;
                if(paper == null) continue;
                if(PaperSizeMatches(paper)) return paper;
                if(user == null && PaperNameStartsWithUser(paper)) user = paper;
                if(named == null && PaperNameHasBothSizes(paper)) named = paper;
            }
            return user ?? named;
        }

        /// <summary>100×200mm に近い寸法（縦横の入れ替わりも可）、または用紙名が USER で始まる。</summary>
        public static bool IsPaperOk(PaperSize paper)
        {
            if(paper == null) return false;
            return PaperSizeMatches(paper) || PaperNameStartsWithUser(paper);
        }

        static bool PaperSizeMatches(PaperSize paper)
        {
            bool portrait = Math.Abs(paper.Width - PaperWidthHundredths) <= PaperTolerance
                && Math.Abs(paper.Height - PaperHeightHundredths) <= PaperTolerance;
            bool swapped = Math.Abs(paper.Width - PaperHeightHundredths) <= PaperTolerance
                && Math.Abs(paper.Height - PaperWidthHundredths) <= PaperTolerance;
            return portrait || swapped;
        }

        static bool PaperNameStartsWithUser(PaperSize paper)
        {
            string name = (paper.PaperName ?? "").Trim();
            return name.StartsWith("USER", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>空白（半角・全角）を除いた文字数。サロゲートペアは1文字。</summary>
        public static int LengthWithoutSpaces(string value)
        {
            if(string.IsNullOrEmpty(value)) return 0;
            string stripped = value.Replace(" ", "").Replace("　", "");
            return new StringInfo(stripped).LengthInTextElements;
        }

        /// <summary>入っていなければメッセージ。印刷・タスクはこの文字列で止める。空の family は MS Gothic として探す。</summary>
        public static string MissingFontMessage(LabelSpec s)
        {
            if(!IsBig(s)) return null;
            string requested = RequestedFamily(s);
            if(FindInstalledFamilyName(requested) != null) return null;
            return "フォント「" + requested + "」がこのパソコンに入っていません。";
        }

        /// <summary>
        /// 名前を1行で描く。フォント名は Family（空なら MS Gothic）。見つからないときはプレビュー用に MS Gothic。
        /// 半角カタカナが1文字でも入るときは、スペースを残して 150pt で1行。かっこ付きはスペースを除き半角のかっこで1行（3文字以下194pt、4文字167pt、5文字以上130pt。文字数はかっことスペースを除く）。
        /// 半角スペースだけがあるときは、スペースのところで分けて印字せず、間を 20mm あけて中央に置く。
        /// どちらも無いとき、1文字は 264pt の太字。漢字などの2文字は左50mm・右150mm（225.5pt）。カタカナだけの2文字と3・4文字は 225.5pt で中央。5文字は180pt、6文字は150pt、7文字以上は130pt。
        /// どれも左右・上下の中央。198.1mm を超えるときは横だけ縮める。太字は1文字だけ。
        /// </summary>
        public static void Draw(Graphics g, LabelSpec s, LabelData d)
        {
            if(g == null || d == null) return;
            string source = d.Person ?? "";
            string name = (s == null ? source.Replace('　', ' ') : LabelCatalog.NameForPrint(s, source)).Trim();
            if(name.Length == 0) return;
            int letters = LengthWithoutSpaces(name);
            if(letters == 0) return;
            string face = FindInstalledFamilyName(RequestedFamily(s)) ?? FontFamily;
            if(HasHalfwidthKatakana(name)) {
                DrawCenteredLine(g, name, face, HalfwidthKatakanaPt, FontStyle.Regular);
                return;
            }
            if(HasParenthesis(name)) {
                DrawCenteredLine(g, ParenthesisLine(name), face, ParenPointSize(LengthWithoutSpacesOrParens(name)), FontStyle.Regular);
                return;
            }
            if(name.IndexOf(' ') >= 0) {
                string[] parts = name.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if(parts.Length >= 2) {
                    DrawSpacedParts(g, parts, face, SpacedPointSize(letters));
                    return;
                }
            }
            if(letters == 2 && !IsKatakanaOnly(name)) {
                string stripped = name.Replace(" ", "").Replace("　", "");
                string first = null, second = null;
                System.Globalization.TextElementEnumerator elements = StringInfo.GetTextElementEnumerator(stripped);
                if(elements.MoveNext()) first = elements.GetTextElement();
                if(elements.MoveNext()) second = elements.GetTextElement();
                if(first != null && second != null) {
                    float spreadBox = Mm(WideBoxMm);
                    float centerY = Mm(LabelHeightMm / 2f);
                    using(Font spreadFont = new Font(face, TwoOrMorePt * 100f / 72f, FontStyle.Regular, GraphicsUnit.Pixel))
                    using(StringFormat spread = new StringFormat(StringFormat.GenericTypographic)) {
                        spread.FormatFlags |= StringFormatFlags.NoWrap;
                        spread.FormatFlags |= StringFormatFlags.NoClip;
                        spread.Alignment = StringAlignment.Center;
                        spread.LineAlignment = StringAlignment.Center;
                        float[] centersX = { Mm(50f), Mm(150f) };
                        string[] glyphs = { first, second };
                        for(int i = 0; i < 2; i++) {
                            GraphicsState spreadState = g.Save();
                            try {
                                g.TranslateTransform(centersX[i], centerY);
                                g.DrawString(glyphs[i], spreadFont, Brushes.Black, new RectangleF(-spreadBox / 2f, -spreadBox / 2f, spreadBox, spreadBox), spread);
                            } finally { g.Restore(spreadState); }
                        }
                    }
                    return;
                }
            }
            bool single = letters == 1;
            float pt = single ? SinglePt : PlainPointSize(letters);
            FontStyle style = single ? FontStyle.Bold : FontStyle.Regular;
            DrawCenteredLine(g, name, face, pt, style);
        }

        /// <summary>半角カタカナ（中点・濁点を含む）が1文字でも入っているか。</summary>
        static bool HasHalfwidthKatakana(string value)
        {
            if(string.IsNullOrEmpty(value)) return false;
            for(int i = 0; i < value.Length; i++) {
                char c = value[i];
                if(c >= '\uFF65' && c <= '\uFF9F') return true;
            }
            return false;
        }

        /// <summary>半角または全角のかっこが入っているか。</summary>
        static bool HasParenthesis(string value)
        {
            if(string.IsNullOrEmpty(value)) return false;
            return value.IndexOf('(') >= 0 || value.IndexOf(')') >= 0 || value.IndexOf('（') >= 0 || value.IndexOf('）') >= 0;
        }

        /// <summary>スペースを除き、全角のかっこを半角にして、1行用の文字列にする。</summary>
        static string ParenthesisLine(string value)
        {
            return (value ?? "").Replace(" ", "").Replace("　", "").Replace('（', '(').Replace('）', ')');
        }

        /// <summary>かっことスペースを除いた文字数。サロゲートペアは1文字。</summary>
        static int LengthWithoutSpacesOrParens(string value)
        {
            if(string.IsNullOrEmpty(value)) return 0;
            string stripped = value.Replace(" ", "").Replace("　", "").Replace("(", "").Replace(")", "").Replace("（", "").Replace("）", "");
            return new StringInfo(stripped).LengthInTextElements;
        }

        /// <summary>かっこ付きの文字サイズ（pt）。3文字以下は 194、4文字は 167、5文字以上は 130。</summary>
        static float ParenPointSize(int letters)
        {
            if(letters <= 3) return ParenPt3;
            if(letters == 4) return ParenPt4;
            return ParenPt5;
        }

        /// <summary>スペースもかっこもないときの文字サイズ（pt）。3・4文字は 225.5、5文字は 180、6文字は 150、7文字以上は 130。</summary>
        static float PlainPointSize(int letters)
        {
            if(letters <= 4) return TwoOrMorePt;
            if(letters == 5) return PlainPt5;
            if(letters == 6) return PlainPt6;
            return PlainPt7;
        }

        /// <summary>1行を左右・上下の中央に置く。198.1mm を超えるときは横だけ縮める。</summary>
        static void DrawCenteredLine(Graphics g, string text, string face, float pt, FontStyle style)
        {
            if(string.IsNullOrEmpty(text)) return;
            float limit = Mm(WidthLimitMm);
            float box = Mm(WideBoxMm);
            using(Font font = new Font(face, pt * 100f / 72f, style, GraphicsUnit.Pixel))
            using(StringFormat measure = new StringFormat(StringFormat.GenericTypographic)) {
                measure.FormatFlags |= StringFormatFlags.NoWrap;
                float width = g.MeasureString(text, font, new PointF(0, 0), measure).Width;
                float sx = width > limit ? limit / width : 1f;
                using(StringFormat format = new StringFormat(StringFormat.GenericTypographic)) {
                    format.FormatFlags |= StringFormatFlags.NoWrap;
                    format.FormatFlags |= StringFormatFlags.NoClip;
                    format.Alignment = StringAlignment.Center;
                    format.LineAlignment = StringAlignment.Center;
                    GraphicsState state = g.Save();
                    try {
                        g.TranslateTransform(Mm(LabelWidthMm / 2f), Mm(LabelHeightMm / 2f));
                        g.ScaleTransform(sx, 1f);
                        g.DrawString(text, font, Brushes.Black, new RectangleF(-box / 2f, -box / 2f, box, box), format);
                    } finally { g.Restore(state); }
                }
            }
        }

        /// <summary>スペースを除いた文字数から、分けて並べるときの大きさ（pt）を決める。</summary>
        static float SpacedPointSize(int letters)
        {
            if(letters <= 2) return SpacedPt2;
            if(letters == 3) return SpacedPt3;
            if(letters == 4) return SpacedPt4;
            if(letters == 5) return SpacedPt5;
            return SpacedPt6;
        }

        /// <summary>全角カタカナ（長音・中点を含む）または半角カタカナだけか。</summary>
        static bool IsKatakanaOnly(string value)
        {
            if(string.IsNullOrEmpty(value)) return false;
            for(int i = 0; i < value.Length; i++) {
                char c = value[i];
                bool full = c >= '\u30A0' && c <= '\u30FF';
                bool half = c >= '\uFF65' && c <= '\uFF9F';
                if(!full && !half) return false;
            }
            return true;
        }

        /// <summary>かたまりを左から並べ、間は 20mm。全体が 198.1mm を超えるときは横だけ同じ倍率で縮め、ラベルの中央に置く。</summary>
        static void DrawSpacedParts(Graphics g, string[] parts, string face, float pt)
        {
            float gap = Mm(PartGapMm);
            float limit = Mm(WidthLimitMm);
            float box = Mm(WideBoxMm);
            using(Font font = new Font(face, pt * 100f / 72f, FontStyle.Regular, GraphicsUnit.Pixel))
            using(StringFormat measure = new StringFormat(StringFormat.GenericTypographic)) {
                measure.FormatFlags |= StringFormatFlags.NoWrap;
                float[] widths = new float[parts.Length];
                float total = 0f;
                for(int i = 0; i < parts.Length; i++) {
                    widths[i] = g.MeasureString(parts[i], font, new PointF(0, 0), measure).Width;
                    total += widths[i];
                }
                if(parts.Length > 1) total += gap * (parts.Length - 1);
                float sx = total > limit ? limit / total : 1f;
                using(StringFormat format = new StringFormat(StringFormat.GenericTypographic)) {
                    format.FormatFlags |= StringFormatFlags.NoWrap;
                    format.FormatFlags |= StringFormatFlags.NoClip;
                    format.Alignment = StringAlignment.Center;
                    format.LineAlignment = StringAlignment.Center;
                    GraphicsState state = g.Save();
                    try {
                        g.TranslateTransform(Mm(LabelWidthMm / 2f), Mm(LabelHeightMm / 2f));
                        g.ScaleTransform(sx, 1f);
                        float left = -total / 2f;
                        for(int i = 0; i < parts.Length; i++) {
                            float center = left + widths[i] / 2f;
                            GraphicsState partState = g.Save();
                            try {
                                g.TranslateTransform(center, 0f);
                                g.DrawString(parts[i], font, Brushes.Black, new RectangleF(-box / 2f, -box / 2f, box, box), format);
                            } finally { g.Restore(partState); }
                            left += widths[i] + gap;
                        }
                    } finally { g.Restore(state); }
                }
            }
        }

        /// <summary>Family の前後の空白を除く。空なら MS Gothic。</summary>
        static string RequestedFamily(LabelSpec s)
        {
            string family = s == null || s.Family == null ? "" : s.Family.Trim();
            return family.Length == 0 ? FontFamily : family;
        }

        /// <summary>
        /// インストール済みフォントの Name と英語名（en-US）を、互換分解・空白除去・大文字小文字無視で比べる。
        /// 見つかったら、インストールされている側の正式名（FontFamily.Name）を返す。
        /// </summary>
        static string FindInstalledFamilyName(string requested)
        {
            if(string.IsNullOrEmpty(requested)) return null;
            using(InstalledFontCollection installed = new InstalledFontCollection()) {
                foreach(FontFamily family in installed.Families) {
                    if(family == null) continue;
                    if(SameFontName(family.Name, requested)) return family.Name;
                    string english = null;
                    try { english = family.GetName(0x0409); }
                    catch { english = null; }
                    if(SameFontName(english, requested)) return family.Name;
                }
            }
            return null;
        }

        static bool SameFontName(string installed, string requested)
        {
            if(string.IsNullOrEmpty(installed) || string.IsNullOrEmpty(requested)) return false;
            return string.Equals(NormalizeFontName(installed), NormalizeFontName(requested), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>FormKC でそろえ、空白（全角・半角）を除く。半角カナ「ｺﾞｼｯｸ」は「ゴシック」になる。</summary>
        static string NormalizeFontName(string value)
        {
            string folded = value.Normalize(NormalizationForm.FormKC);
            StringBuilder builder = new StringBuilder(folded.Length);
            for(int i = 0; i < folded.Length; i++) if(!char.IsWhiteSpace(folded[i])) builder.Append(folded[i]);
            return builder.ToString();
        }

        static bool PaperNameHasBothSizes(PaperSize paper)
        {
            string name = (paper.PaperName ?? "").Normalize(NormalizationForm.FormKC);
            return name.Contains("100") && name.Contains("200");
        }

        static float Mm(float millimetres) { return millimetres / 0.254f; }
    }
}
