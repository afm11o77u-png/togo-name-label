using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace UnifiedLabels
{
    /// <summary>
    /// 部署・氏名2段の1人ぶん。上の行が段・部署名・役職、下の行が氏名・枚数・削除。
    /// 値は ComboBox.Text / TextBox.Text から直接読む。
    /// </summary>
    public sealed class DeptNamePairPersonPanel : Panel
    {
        public const int PanelWidth = 296;
        public const int PanelHeight = 84;

        const int NumberWidth = 22;
        const int FieldLeft = 24;
        const int Gap = 4;
        const int TierWidth = 52;
        const int DeptWidth = 118;
        const int TitleWidth = 90;
        const int DeptWide = 212;
        const int NameWidth = 174;
        const int CopiesWidth = 50;
        const int DeleteWidth = 36;
        const int CaptionTop = 0;
        const int FieldTop = 16;
        const int Caption2Top = 42;
        const int Field2Top = 56;
        const int FieldHeight = 24;

        readonly Font captionFont = new Font("Yu Gothic UI", 8f, FontStyle.Regular, GraphicsUnit.Point);
        readonly Font fieldFont = new Font("Yu Gothic UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
        readonly Label numberLabel = new Label();
        readonly Label tierCaption;
        readonly Label deptCaption;
        readonly Label titleCaption;
        readonly Label nameCaption;
        readonly Label copiesCaption;
        readonly ComboBox tierCombo = new ComboBox();
        readonly ComboBox departmentCombo = new ComboBox();
        readonly ComboBox titleCombo = new ComboBox();
        readonly TextBox nameBox = new TextBox();
        readonly NumericUpDown copiesUpDown = new NumericUpDown();
        readonly Button deleteButton = new Button();
        bool suspend;

        public event EventHandler Changed;
        public event EventHandler DeleteClicked;

        public DeptNamePairPersonPanel()
        {
            Size = new Size(PanelWidth, PanelHeight);
            BackColor = Color.White;
            TabStop = false;

            numberLabel.Font = fieldFont;
            numberLabel.ForeColor = Color.FromArgb(70, 74, 80);
            numberLabel.BackColor = Color.White;
            numberLabel.TextAlign = ContentAlignment.MiddleCenter;
            numberLabel.SetBounds(0, 34, NumberWidth, 18);
            Controls.Add(numberLabel);

            int tierX = FieldLeft;
            int deptX = FieldLeft + TierWidth + Gap;
            int titleX = deptX + DeptWidth + Gap;
            int copiesX = titleX;
            int deleteX = copiesX + CopiesWidth + Gap;

            tierCaption = AddCaption("段", tierX, TierWidth, CaptionTop);
            deptCaption = AddCaption("部署名", deptX, DeptWidth, CaptionTop);
            titleCaption = AddCaption("役職（任意）", titleX, TitleWidth, CaptionTop);
            nameCaption = AddCaption("氏名", FieldLeft, NameWidth, Caption2Top);
            copiesCaption = AddCaption("枚数", copiesX, CopiesWidth, Caption2Top);

            SetupTier(tierCombo, tierX, TierWidth);
            SetupChoice(departmentCombo, deptX, DeptWidth);
            SetupChoice(titleCombo, titleX, TitleWidth);
            nameBox.Font = fieldFont;
            nameBox.MaxLength = 40;
            nameBox.SetBounds(FieldLeft, Field2Top, NameWidth, FieldHeight);
            nameBox.TabIndex = 3;
            nameBox.TextChanged += delegate { RaiseChanged(); };
            Controls.Add(nameBox);

            copiesUpDown.Font = fieldFont;
            copiesUpDown.Minimum = 1;
            copiesUpDown.Maximum = 30;
            copiesUpDown.Value = 3;
            copiesUpDown.ImeMode = ImeMode.Disable;
            copiesUpDown.TextAlign = HorizontalAlignment.Right;
            copiesUpDown.SetBounds(copiesX, Field2Top, CopiesWidth, FieldHeight);
            copiesUpDown.TabIndex = 4;
            copiesUpDown.ValueChanged += delegate { RaiseChanged(); };
            Controls.Add(copiesUpDown);

            deleteButton.Font = captionFont;
            deleteButton.Text = "削除";
            deleteButton.SetBounds(deleteX, Field2Top, DeleteWidth, FieldHeight);
            deleteButton.TabIndex = 5;
            deleteButton.Click += delegate {
                EventHandler handler = DeleteClicked;
                if(handler != null) handler(this, EventArgs.Empty);
            };
            Controls.Add(deleteButton);

            ApplyTierChrome();
        }

        public int Number
        {
            set { numberLabel.Text = value.ToString(CultureInfo.InvariantCulture); }
        }

        public DeptNamePairEntry ToEntry()
        {
            DeptNamePairEntry entry = new DeptNamePairEntry();
            entry.TwoTier = (tierCombo.Text ?? "") != "1段";
            entry.Department = Clean(departmentCombo.Text);
            entry.Title = Clean(titleCombo.Text);
            entry.Person = Clean(nameBox.Text);
            entry.Copies = (int)copiesUpDown.Value;
            return entry;
        }

        public void SetEntry(DeptNamePairEntry entry)
        {
            if(entry == null) entry = new DeptNamePairEntry();
            suspend = true;
            try {
                string tierText = entry.TwoTier ? "2段" : "1段";
                if((tierCombo.SelectedItem as string) != tierText) tierCombo.SelectedItem = tierText;
                departmentCombo.Text = entry.Department ?? "";
                titleCombo.Text = entry.Title ?? "";
                nameBox.Text = entry.Person ?? "";
                decimal copies = entry.Copies;
                if(copies < copiesUpDown.Minimum) copies = copiesUpDown.Minimum;
                if(copies > copiesUpDown.Maximum) copies = copiesUpDown.Maximum;
                copiesUpDown.Value = copies;
                ApplyTierChrome();
            } finally { suspend = false; }
        }

        public void SetChoices(string[] departments, string[] titles)
        {
            suspend = true;
            try {
                FillCombo(departmentCombo, departments);
                FillCombo(titleCombo, titles);
            } finally { suspend = false; }
        }

        public void FocusDepartment()
        {
            if(departmentCombo.CanFocus) departmentCombo.Focus();
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing) {
                captionFont.Dispose();
                fieldFont.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using(Pen pen = new Pen(Color.FromArgb(210, 214, 218)))
                e.Graphics.DrawLine(pen, 0, Height - 1, Width - 1, Height - 1);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            DeptNamePairListPanel list = Parent as DeptNamePairListPanel;
            if(list != null) {
                list.ScrollByWheel(e.Delta);
                HandledMouseEventArgs handled = e as HandledMouseEventArgs;
                if(handled != null) handled.Handled = true;
                return;
            }
            base.OnMouseWheel(e);
        }

        Label AddCaption(string text, int x, int width, int y)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = captionFont;
            label.ForeColor = Color.FromArgb(110, 114, 120);
            label.BackColor = Color.White;
            label.AutoSize = false;
            label.AutoEllipsis = true;
            label.TextAlign = ContentAlignment.BottomLeft;
            label.SetBounds(x, y, width, 13);
            Controls.Add(label);
            return label;
        }

        void SetupTier(ComboBox box, int x, int width)
        {
            box.Font = fieldFont;
            box.DropDownStyle = ComboBoxStyle.DropDownList;
            box.Items.AddRange(new object[] { "2段", "1段" });
            box.SelectedIndex = 0;
            box.SetBounds(x, FieldTop, width, FieldHeight);
            box.TabIndex = 0;
            box.SelectedIndexChanged += delegate {
                ApplyTierChrome();
                RaiseChanged();
            };
            Controls.Add(box);
        }

        void SetupChoice(ComboBox box, int x, int width)
        {
            box.Font = fieldFont;
            box.DropDownStyle = ComboBoxStyle.DropDown;
            box.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
            box.AutoCompleteSource = AutoCompleteSource.ListItems;
            box.MaxLength = 40;
            box.SetBounds(x, FieldTop, width, FieldHeight);
            box.TabIndex = box == departmentCombo ? 1 : 2;
            box.TextChanged += delegate { RaiseChanged(); };
            Controls.Add(box);
        }

        void ApplyTierChrome()
        {
            bool one = (tierCombo.Text ?? "") == "1段";
            titleCaption.Visible = titleCombo.Visible = !one;
            nameCaption.Visible = nameBox.Visible = !one;
            deptCaption.Text = one ? "印字する文字" : "部署名";
            int width = one ? DeptWide : DeptWidth;
            deptCaption.Width = width;
            departmentCombo.Width = width;
        }

        static void FillCombo(ComboBox box, string[] values)
        {
            string keep = box.Text ?? "";
            box.BeginUpdate();
            try {
                box.Items.Clear();
                if(values != null) {
                    for(int i = 0; i < values.Length; i++) {
                        string value = values[i] ?? "";
                        if(!box.Items.Contains(value)) box.Items.Add(value);
                    }
                }
                if(!box.Items.Contains("")) box.Items.Insert(0, "");
                if(keep.Length > 0 && !box.Items.Contains(keep)) box.Items.Add(keep);
            } finally { box.EndUpdate(); }
            if((box.Text ?? "") != keep) box.Text = keep;
        }

        static string Clean(string value)
        {
            return (value ?? "").Replace('　', ' ').Trim();
        }

        void RaiseChanged()
        {
            if(suspend) return;
            EventHandler handler = Changed;
            if(handler != null) handler(this, EventArgs.Empty);
        }
    }

    /// <summary>1人ぶんの入力を上から積む。入りきらないときは縦にスクロールする。</summary>
    public sealed class DeptNamePairListPanel : Panel
    {
        readonly List<DeptNamePairPersonPanel> people = new List<DeptNamePairPersonPanel>();
        readonly WheelFilter wheelFilter;
        string[] departments = new string[0];
        string[] titles = new string[0];
        bool suspend;
        bool layingOut;

        public event EventHandler Changed;

        public DeptNamePairListPanel()
        {
            AutoScroll = true;
            BackColor = Color.White;
            BorderStyle = BorderStyle.FixedSingle;
            TabStop = false;
            wheelFilter = new WheelFilter(this);
            Application.AddMessageFilter(wheelFilter);
        }

        public DeptNamePairPersonPanel AddPerson(DeptNamePairEntry entry, string[] departmentChoices, string[] titleChoices)
        {
            departments = departmentChoices ?? new string[0];
            titles = titleChoices ?? new string[0];
            DeptNamePairPersonPanel person = CreatePerson(entry);
            LayoutPeople();
            ScrollControlIntoView(person);
            person.FocusDepartment();
            RaiseChanged();
            return person;
        }

        public List<DeptNamePairEntry> ReadRows()
        {
            List<DeptNamePairEntry> rows = new List<DeptNamePairEntry>();
            for(int i = 0; i < people.Count; i++) rows.Add(people[i].ToEntry());
            return rows;
        }

        public void SetRows(List<DeptNamePairEntry> rows, string[] departmentChoices, string[] titleChoices)
        {
            suspend = true;
            try {
                ClearPeople();
                departments = departmentChoices ?? new string[0];
                titles = titleChoices ?? new string[0];
                if(rows != null) {
                    for(int i = 0; i < rows.Count; i++) CreatePerson(rows[i]);
                }
                LayoutPeople();
            } finally { suspend = false; }
        }

        public void SetChoices(string[] departmentChoices, string[] titleChoices)
        {
            departments = departmentChoices ?? new string[0];
            titles = titleChoices ?? new string[0];
            for(int i = 0; i < people.Count; i++) people[i].SetChoices(departments, titles);
        }

        public void ScrollByWheel(int delta)
        {
            if(delta == 0) return;
            int lines = SystemInformation.MouseWheelScrollLines;
            int dy;
            if(lines < 0) dy = delta > 0 ? -ClientSize.Height : ClientSize.Height;
            else if(lines == 0) return;
            else dy = -(delta / 120) * lines * 18;
            int y = -AutoScrollPosition.Y + dy;
            if(y < 0) y = 0;
            AutoScrollPosition = new Point(0, y);
        }

        protected override void OnResize(EventArgs eventArgs)
        {
            base.OnResize(eventArgs);
            if(!layingOut) LayoutPeople();
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing && wheelFilter != null) Application.RemoveMessageFilter(wheelFilter);
            base.Dispose(disposing);
        }

        DeptNamePairPersonPanel CreatePerson(DeptNamePairEntry entry)
        {
            DeptNamePairPersonPanel person = new DeptNamePairPersonPanel();
            person.SetChoices(departments, titles);
            person.SetEntry(entry ?? new DeptNamePairEntry());
            person.Changed += OnPersonChanged;
            person.DeleteClicked += OnPersonDelete;
            people.Add(person);
            Controls.Add(person);
            return person;
        }

        void ClearPeople()
        {
            for(int i = 0; i < people.Count; i++) Detach(people[i]);
            people.Clear();
        }

        void Detach(DeptNamePairPersonPanel person)
        {
            person.Changed -= OnPersonChanged;
            person.DeleteClicked -= OnPersonDelete;
            Controls.Remove(person);
            person.Dispose();
        }

        void OnPersonChanged(object sender, EventArgs e)
        {
            if(suspend) return;
            RaiseChanged();
        }

        void OnPersonDelete(object sender, EventArgs e)
        {
            DeptNamePairPersonPanel person = sender as DeptNamePairPersonPanel;
            if(person == null) return;
            // クリック処理の途中で Dispose しない。
            if(IsHandleCreated) BeginInvoke((MethodInvoker)delegate { RemovePerson(person); });
            else RemovePerson(person);
        }

        void RemovePerson(DeptNamePairPersonPanel person)
        {
            if(person == null || !people.Contains(person)) return;
            people.Remove(person);
            Detach(person);
            LayoutPeople();
            RaiseChanged();
        }

        void LayoutPeople()
        {
            if(layingOut) return;
            layingOut = true;
            SuspendLayout();
            try {
                int saved = -AutoScrollPosition.Y;
                AutoScrollPosition = new Point(0, 0);
                int width = DeptNamePairPersonPanel.PanelWidth;
                int y = 0;
                for(int i = 0; i < people.Count; i++) {
                    people[i].Number = i + 1;
                    people[i].TabIndex = i;
                    people[i].SetBounds(0, y, width, DeptNamePairPersonPanel.PanelHeight);
                    y += DeptNamePairPersonPanel.PanelHeight;
                }
                AutoScrollMinSize = new Size(0, y);
                int max = ClientSize.Height > 0 ? Math.Max(0, y - ClientSize.Height) : 0;
                if(saved > max) saved = max;
                if(saved > 0) AutoScrollPosition = new Point(0, saved);
            } finally {
                ResumeLayout(true);
                layingOut = false;
            }
        }

        void RaiseChanged()
        {
            if(suspend) return;
            EventHandler handler = Changed;
            if(handler != null) handler(this, EventArgs.Empty);
        }

        static DeptNamePairListPanel Find(Control control)
        {
            for(Control c = control; c != null; c = c.Parent) {
                DeptNamePairListPanel list = c as DeptNamePairListPanel;
                if(list != null) return list;
            }
            return null;
        }

        /// <summary>この一覧の上にあるコンボや枚数は、ホイールで値を変えない。一覧だけをスクロールする。</summary>
        sealed class WheelFilter : IMessageFilter
        {
            readonly DeptNamePairListPanel list;
            public WheelFilter(DeptNamePairListPanel list) { this.list = list; }

            public bool PreFilterMessage(ref Message m)
            {
                if(m.Msg != 0x020A || list == null || !list.IsHandleCreated || !list.Visible) return false;
                Control target = Control.FromHandle(m.HWnd);
                if(target == null) target = Control.FromChildHandle(m.HWnd);
                if(target == null || Find(target) != list) return false;
                ComboBox combo = target as ComboBox;
                if(combo == null) {
                    for(Control c = target; c != null && c != list; c = c.Parent) {
                        combo = c as ComboBox;
                        if(combo != null) break;
                    }
                }
                if(combo != null && combo.DroppedDown) return false;
                list.ScrollByWheel(unchecked((short)((m.WParam.ToInt64() >> 16) & 0xffff)));
                return true;
            }
        }
    }
}
