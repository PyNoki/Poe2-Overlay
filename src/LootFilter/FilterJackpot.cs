using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed class JackpotOptions
{
    public bool Bases=true, Uniques=true, Inspect=false;
    public decimal Minimum=25m;
    public string Unit="chaos";
}

internal sealed class FilterJackpot : Form
{
    private readonly CheckBox bases = new CheckBox { AutoSize=true, Text="Normal crafting bases by item level" };
    private readonly CheckBox uniques = new CheckBox { AutoSize=true, Text="Unidentified uniques with a single matching base" };
    private readonly CheckBox inspect = new CheckBox { AutoSize=true, Text="Mark Tier 4+ rare boots and gloves eligible for top rolls in blue" };
    private readonly NumericUpDown floor = new NumericUpDown { Width=98, DecimalPlaces=2, Minimum=.01m, Maximum=100000, Increment=1 };
    private readonly ComboBox unit = new ComboBox { Width=100, DropDownStyle=ComboBoxStyle.DropDownList };
    private readonly DataGridView list = new DataGridView();
    private readonly FilterMarket data;
    private readonly FilterState state;
    private readonly Label hint = new Label { AutoSize=true, ForeColor=Color.FromArgb(255,221,159) };

    internal JackpotOptions Result
    {
        get { return new JackpotOptions { Bases=bases.Checked, Uniques=uniques.Checked, Inspect=inspect.Checked,
            Minimum=floor.Value, Unit=(string)unit.SelectedItem }; }
    }

    internal FilterJackpot(FilterState state, FilterMarket data)
    {
        this.state=state;
        this.data=data;
        var options=state.Jackpot;
        Text="Poe2 Overlay   ·   Potential jackpots";
        Font=new Font("Segoe UI",10f);
        BackColor=Color.FromArgb(21,25,34);
        ForeColor=Color.FromArgb(233,240,249);
        StartPosition=FormStartPosition.CenterParent;
        ClientSize=new Size(740,548);
        MinimumSize=new Size(705,530);
        MinimizeBox=false;
        ShowInTaskbar=false;
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill, ColumnCount=1,RowCount=10,Padding=new Padding(14),AutoScroll=true};
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        Controls.Add(layout);
        for(int i=0;i<10;i++) layout.RowStyles.Add(i==5 ? new RowStyle(SizeType.Percent,100) : new RowStyle(SizeType.AutoSize));
        var row = new FlowLayoutPanel { Dock=DockStyle.Fill, AutoSize=true };
        row.Controls.Add(new Label { Text="Purple star and sound from",AutoSize=true,Margin=new Padding(3,6,9,3)});
        unit.Items.AddRange(new[]{"chaos","div","ex"});
        unit.SelectedItem=options.Unit;
        if (unit.SelectedIndex<0) unit.SelectedIndex=0;
        floor.Value=Math.Max(floor.Minimum,Math.Min(floor.Maximum,options.Minimum));
        row.Controls.Add(floor);
        row.Controls.Add(unit);
        layout.Controls.Add(row,0,0);
        bases.Checked=options.Bases;
        uniques.Checked=options.Uniques;
        inspect.Checked=options.Inspect;
        layout.Controls.Add(bases,0,1);
        layout.Controls.Add(uniques,0,2);
        layout.Controls.Add(new Label {Text="P10 is the 10th percentile of asking prices. At least 30 listings required. Sales may differ.",
            AutoSize=true,ForeColor=Color.FromArgb(173,193,210),Margin=new Padding(3,6,3,5)},0,3);
        layout.Controls.Add(hint,0,4);
        list.Dock=DockStyle.Fill;
        list.ReadOnly=true;
        list.AllowUserToAddRows=false;
        list.AllowUserToDeleteRows=false;
        list.AllowUserToResizeRows=false;
        list.RowHeadersVisible=false;
        list.SelectionMode=DataGridViewSelectionMode.FullRowSelect;
        list.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
        list.BackgroundColor=Color.FromArgb(13,16,23);
        list.GridColor=Color.FromArgb(49,62,75);
        list.EnableHeadersVisualStyles=false;
        list.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(36,47,65);
        list.ColumnHeadersDefaultCellStyle.ForeColor=ForeColor;
        list.DefaultCellStyle.BackColor=list.BackgroundColor;
        list.DefaultCellStyle.ForeColor=ForeColor;
        list.DefaultCellStyle.SelectionBackColor=Color.FromArgb(65,54,93);
        list.RowTemplate.Height=26;
        foreach(string name in new[]{"Base","Match","P10","Listings","As of (UTC)"}) list.Columns.Add(name,name);
        list.Columns[0].FillWeight=192;
        list.Columns[1].FillWeight=124;
        list.Columns[3].FillWeight=69;
        list.Columns[4].FillWeight=103;
        layout.Controls.Add(list,0,5);
        layout.Controls.Add(inspect,0,6);
        layout.Controls.Add(new Label { AutoSize=true,Text="Boots can roll 35% movement speed at item level 82. Gloves can roll 14–16% attack speed at 60.\nBlue means inspect. The hidden modifiers and their individual prices are unknown.",
            ForeColor=Color.FromArgb(173,193,210),Margin=new Padding(3,0,3,10) },0,7);
        var bar=new FlowLayoutPanel { Dock=DockStyle.Fill, AutoSize=true, FlowDirection=FlowDirection.RightToLeft };
        var ok=new Button {Text="Save and update",AutoSize=true,DialogResult=DialogResult.OK,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(36,98,83)};
        var cancel=new Button {Text="Cancel",AutoSize=true,DialogResult=DialogResult.Cancel,FlatStyle=FlatStyle.Flat};
        bar.Controls.Add(ok);bar.Controls.Add(cancel);
        layout.Controls.Add(bar,0,8);
        AcceptButton=ok; CancelButton=cancel;
        unit.SelectedIndexChanged+=delegate{Preview();};
        floor.ValueChanged+=delegate{Preview();};
        bases.CheckedChanged+=delegate{Preview();};
        uniques.CheckedChanged+=delegate{Preview();};
        Preview();
    }

    private void Preview()
    {
        list.Rows.Clear();
        if (data==null || !data.Fresh) { hint.Text="Update prices for a current preview."; return; }
        string currency = (string)unit.SelectedItem;
        decimal factor = currency=="chaos"?data.Chaos:currency=="div"?data.Divine:1m;
        if (factor<=0) {hint.Text="No current conversion for this league.";return;}
        var names=FilterCatalog.Build(null,null).Where(e=>e.Gear).Select(e=>e.Name).ToArray();
        var matches = data.Bases.Where(b=>bases.Checked).Concat(data.Uniques.Where(b=>uniques.Checked))
            .Where(b=>b.Exalted>=floor.Value*factor && names.Contains(b.Name)).OrderByDescending(b=>b.Exalted);
        foreach (var b in matches)
        {
            bool unique = data.Uniques.Contains(b);
            if (state.Options.Rules.ContainsKey((unique?"Unique:":"Gear:")+b.Name)) continue;
            string band=unique?"Unique": "Normal "+(b.MaxLevel==0?b.MinLevel+"+":b.MinLevel==b.MaxLevel?
                b.MinLevel.ToString():b.MinLevel+"–"+b.MaxLevel);
            list.Rows.Add(b.Name,band,(b.Exalted/factor).ToString("0.##")+" "+currency,b.Listings,b.AsOfUtc.ToString("dd MMM yyyy"));
        }
        hint.Text=list.Rows.Count+" eligible matches   ·   "+data.League+"   ·   Saved item overrides take priority";
    }
}
