using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using KomuDesk.Core;
namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private const string SwapConfirmTitle="交換の確認",StaffImportTitle="時間割表の確認";
    private StaffBook? demoStaff;
    private (DateTime Date,int Period)? swapPick;private string swapMode="swap",swapNote="",swapLast="";private DateTime? swapWeek;
    private StaffBook? ReadStaff()=>demo?demoStaff??=DemoData.Staff(data):StaffVault.Load(StaffVault.PathName);
    private void SaveStaff(StaffBook book){book.Validate();if(demo)demoStaff=book.Clone();else StaffVault.Save(StaffVault.PathName,book);}
    private static string ShortDay(DateTime d)=>d.ToString("M/d（ddd）",System.Globalization.CultureInfo.GetCultureInfo("ja-JP"));
    private FrameworkElement BuildSwapPage(Action<Action> modal)
    {
        var p=new StackPanel();p.Children.Add(Text("授業の交換",24,true));StaffBook? book;
        try{book=ReadStaff();}
        catch(Exception)
        {
            Add(p,Text("保存した時間割表を読み込めません。ファイルは変更していません。",13,false,LateTone.Accent),Tool("restore","暗号化データの保全・復元",()=>modal(PrivateDataRecovery)));return PageScroll(p);
        }
        if(book==null||book.YearFrom!=data.YearFrom)
        {
            var start=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(12,20,12,20)};var open=Primary("spreadsheet","時間割表（Excel）を選ぶ",()=>modal(ImportStaff));open.HorizontalAlignment=HorizontalAlignment.Center;open.Margin=new Thickness(0,12,0,12);
            var lead=Text(book==null?"全員の時間割表から、交換できる相手を探します。":"新しい年度の時間割表を選んでください。",16,true);lead.TextAlignment=TextAlignment.Center;var safe=Text("先生の名前と時間割は、暗号化してこのPCだけに保存します。",12,false,Muted);safe.TextAlignment=TextAlignment.Center;
            Add(start,lead,open,safe);p.Children.Add(CardBox(start));return PageScroll(p);
        }
        var board=new SwapBoard(data,book,DateTime.Now);var yearFrom=SchoolData.ParseDate(data.YearFrom);var yearTo=SchoolData.ParseDate(data.YearTo);
        // A week that is already over is not where an exchange starts.
        var today=DateTime.Today.DayOfWeek==DayOfWeek.Sunday?DateTime.Today.AddDays(1):DateTime.Today;var week=Agenda.WeekStart(swapWeek??(today<yearFrom?yearFrom:today>yearTo?yearTo:today));
        void Go(DateTime to){swapWeek=to;swapNote="";refreshManagement?.Invoke();}
        void Pick((DateTime,int)? at){swapPick=at;swapNote="";refreshManagement?.Invoke();}
        if(swapPick is {} old&&board.WhyNotMovable(old.Date,old.Period)!=null)swapPick=null;
        var picked=swapPick;var label=picked is {} at?board.At(board.Me,at.Date,at.Period)!.Label:"";

        var bar=new WrapPanel();Add(bar,Tool("classes",board.Me.Name,()=>modal(()=>ChooseMe(book))),Tool("spreadsheet","時間割表を入れ替える",()=>modal(ImportStaff)));bar.Children.OfType<Button>().First().ToolTip="自分の名前を選び直す";p.Children.Add(bar);
        var guide=new DockPanel{LastChildFill=true};
        if(picked is {} source)
        {
            var again=Tool("close","選び直す",()=>Pick(null));DockPanel.SetDock(again,Dock.Right);guide.Children.Add(again);
            guide.Children.Add(Text($"{ShortDay(source.Date)} {source.Period}限　{label}",18,true));
        }
        else guide.Children.Add(Text("動かしたい授業を押してください。",16,true));
        p.Children.Add(new Border{Background=Soft,CornerRadius=new CornerRadius(8),Padding=new Thickness(12,8,8,8),Margin=new Thickness(0,6,0,4),Child=guide});
        if(picked!=null)p.Children.Add(Segments(swapMode,id=>{swapMode=id;swapNote="";refreshManagement?.Invoke();},("swap","switch-time","交換する"),("cover","classes","代わってもらう")));
        if(swapNote!="")
        {
            var note=new WrapPanel{Margin=new Thickness(2,4,0,4)};var line=Text(swapNote,13,true,swapLast==""?LateTone.Accent:LessonTone.Accent);line.VerticalAlignment=VerticalAlignment.Center;line.Margin=new Thickness(0,0,8,0);note.Children.Add(line);
            if(book.Swaps.Find(s=>s.Id==swapLast) is {} made)note.Children.Add(CopySwap(made));p.Children.Add(note);
        }

        bool searching=picked!=null&&swapMode=="swap";var options=searching?board.Swaps(picked!.Value.Date,picked.Value.Period,week):Array.Empty<SwapOption>();
        void Offer(SwapOption[] choices,Button from)
        {
            if(choices.Length==1){modal(()=>ConfirmSwap(choices[0]));return;}
            var menu=new ContextMenu{PlacementTarget=from,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom};
            foreach(var c in choices)MenuAction(menu,c.Partner.Name+"先生",()=>modal(()=>ConfirmSwap(c)));menu.IsOpen=true;
        }
        if(picked!=null&&swapMode=="cover")
        {
            var date=picked.Value.Date;var covers=board.Covers(date,picked.Value.Period);
            p.Children.Add(Text(covers.Length==0?"この時間に空いている先生はいません。":"この時間に空いている先生",14,true));
            var near=new WrapPanel();var rest=new WrapPanel();int shown=0;
            foreach(var c in covers)
            {
                int n=board.Count(c.Partner,date,date);var face=new StackPanel{Width=176};var tags=new WrapPanel{Margin=new Thickness(0,3,0,0)};
                if(board.SameSubject(c.Partner))tags.Children.Add(Badge("同じ教科","#E0EFE6"));if(SwapBoard.Knows(c.Partner,label))tags.Children.Add(Badge(label+"を担当","#E8EFF8"));
                Add(face,Text(c.Partner.Name+"先生",14,true),Text(string.Join(" · ",new[]{c.Partner.Subject,$"この日 {n} → {n+1}コマ"}.Where(x=>x!="")),12,false,Muted),tags);
                var button=WidgetButton(face,"代わってもらう "+c.Partner.Name,()=>modal(()=>ConfirmSwap(c)));button.HorizontalContentAlignment=HorizontalAlignment.Left;button.VerticalContentAlignment=VerticalAlignment.Top;button.Margin=new Thickness(3);button.Padding=new Thickness(9,7,9,7);button.MinHeight=76;
                (shown++<9?near:rest).Children.Add(button);
            }
            p.Children.Add(near);if(rest.Children.Count>0)p.Children.Add(new Expander{Header="ほかの先生 "+rest.Children.Count+"人",Content=rest});
        }
        else
        {
            var nav=new WrapPanel{Margin=new Thickness(0,2,0,2)};var before=Tool("chevron-left","前週",()=>Go(week.AddDays(-7)));var after=Tool("chevron-right","翌週",()=>Go(week.AddDays(7)));before.IsEnabled=week>yearFrom;after.IsEnabled=week.AddDays(7)<=yearTo;
            Add(nav,before,Tool("calendar-today","今週",()=>Go(DateTime.Today)),after,Text("  "+DayText(week)+" ～ "+DayText(week.AddDays(6)),14,true));p.Children.Add(nav);
            if(searching&&options.All(o=>o.Blocked!=""))
            {
                var none=new WrapPanel{Margin=new Thickness(2,2,0,4)};none.Children.Add(Text("この週に交換できるコマはありません。",13,true));
                if(board.NextWeekWithSwap(picked!.Value.Date,picked.Value.Period,week.AddDays(7)) is DateTime next)none.Children.Add(Tool("chevron-right","次に交換できる週へ",()=>Go(next)));
                else none.Children.Add(Tool("classes","代わってもらう先生を探す",()=>{swapMode="cover";refreshManagement?.Invoke();}));p.Children.Add(none);
            }
            p.Children.Add(SwapWeek(board,week,picked,options,Pick,Offer));
        }
        SwapHistory(p,book,modal);return PageScroll(p);
    }
    private FrameworkElement SwapWeek(SwapBoard board,DateTime week,(DateTime Date,int Period)? picked,SwapOption[] options,Action<(DateTime,int)?> pick,Action<SwapOption[],Button> offer)
    {
        var periods=data.Bells.Select(b=>b.Number).Order().ToArray();var dates=Enumerable.Range(0,7).Select(i=>week.AddDays(i)).Where(d=>d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)||board.Taught(d)).ToArray();
        var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(48)});foreach(var _ in dates)grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star),MinWidth=84});
        for(int i=0;i<=periods.Length;i++)grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        void Put(UIElement element,int r,int c){Grid.SetRow(element,r);Grid.SetColumn(element,c);grid.Children.Add(element);}
        for(int j=0;j<dates.Length;j++)
        {
            bool open=board.Taught(dates[j]);var head=Text(ShortDay(dates[j])+(open?"":"\n授業なし"),12,true,open?Ink:Muted);head.TextAlignment=TextAlignment.Center;head.Margin=new Thickness(2,5,2,5);
            Put(new Border{Child=head,Background=dates[j]==DateTime.Today?Soft:Brushes.Transparent,CornerRadius=new CornerRadius(6)},0,j+1);
        }
        for(int i=0;i<periods.Length;i++)
        {
            int n=periods[i];var number=Text(n+"限",13,true);number.VerticalAlignment=VerticalAlignment.Center;number.HorizontalAlignment=HorizontalAlignment.Center;Put(number,i+1,0);
            for(int j=0;j<dates.Length;j++)
            {
                var d=dates[j];var slot=board.At(board.Me,d,n);var here=options.Where(o=>o.ToDate==d&&o.ToPeriod==n).ToArray();var free=here.Where(o=>o.Blocked=="").ToArray();var where=ShortDay(d)+" "+n+"限";
                if(picked==(d,n)||free.Length>0||here.Length>0||picked==null&&slot?.Kind=="lesson")
                {
                    bool chosen=picked==(d,n);var face=new StackPanel();Button? button=null;
                    TextBlock Line(string text,double size,bool strong,Brush color){var t=Text(text,size,strong,color);t.TextAlignment=TextAlignment.Center;return t;}
                    if(chosen){Add(face,Line(slot!.Label,14,true,Ink),Line("動かす授業",10,false,Muted));button=WidgetButton(face,"選び直す "+where,()=>pick(null));button.Background=LessonTone.Fill;button.BorderBrush=Ink;button.BorderThickness=new Thickness(2);}
                    else if(free.Length>0)
                    {
                        Add(face,Line(string.Join("\n",free.Take(2).Select(o=>o.Partner.Name)),13,true,LessonTone.Accent),Line(free.Length>2?"ほか"+(free.Length-2)+"人と交換":"と交換",10,false,LessonTone.Accent));
                        button=WidgetButton(face,"交換する "+where+" "+string.Join("・",free.Select(o=>o.Partner.Name)),()=>offer(free,button!));button.Background=LessonTone.Fill;button.BorderBrush=LessonTone.Accent;button.BorderThickness=new Thickness(2);
                    }
                    else if(here.Length>0)
                    {
                        var why=string.Join("\n",here.Select(o=>o.Blocked).Distinct());Add(face,Line(string.Join("\n",here.Take(2).Select(o=>o.Partner.Name)),11,false,Muted),Line("交換できません",10,false,Muted));
                        button=WidgetButton(face,"交換できない "+where,()=>{swapNote=why;swapLast="";refreshManagement?.Invoke();});button.ToolTip=why;button.Background=Paper;
                    }
                    else
                    {
                        var fixedBy=board.WhyNotMovable(d,n);Add(face,Line(slot!.Label,14,true,fixedBy==null?Ink:Muted));if(board.MyLesson(d,n)?.State=="confirmed")face.Children.Add(Line("実施済み",10,false,Muted));
                        button=WidgetButton(face,"動かす授業 "+where+" "+slot.Label,()=>{if(fixedBy==null)pick((d,n));else{swapNote=fixedBy;swapLast="";refreshManagement?.Invoke();}});button.Background=fixedBy==null?White:Paper;
                    }
                    button.Margin=new Thickness(2);button.MinHeight=50;Put(button,i+1,j+1);continue;
                }
                var quiet=Text(slot?.Kind=="off"?"":slot?.Label??"",12,false,Muted);quiet.TextAlignment=TextAlignment.Center;quiet.VerticalAlignment=VerticalAlignment.Center;
                Put(new Border{Child=quiet,Background=board.Open(d,n)?Paper:Soft,CornerRadius=new CornerRadius(6),Margin=new Thickness(2),MinHeight=50},i+1,j+1);
            }
        }
        return new ScrollViewer{Content=grid,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
    }
    private void ConfirmSwap(SwapOption option)
    {
        SwapPlan plan;StaffBook before;
        try{before=ReadStaff()!;plan=new SwapBoard(data,before,DateTime.Now).Plan(option);}catch(Exception e){Error(e);return;}
        var w=Dialog(SwapConfirmTitle,470,560);var p=new StackPanel();var partner=option.Partner.Name+"先生";
        void Move(DateTime date,int period,string from,string to)
        {
            var row=new StackPanel();Add(row,Text($"{DayText(date)} {period}限　{option.Label}",15,true),Text(from+"  →  "+to,14,false));p.Children.Add(CardBox(row));
        }
        Move(option.FromDate,option.FromPeriod,"自分",partner);if(option.ToDate is DateTime back)Move(back,option.ToPeriod,partner,"自分");
        foreach(var c in option.Cautions){var caution=Text(c,12,false,TaskTone.Accent);caution.TextWrapping=TextWrapping.Wrap;p.Children.Add(new Border{Background=TaskTone.Fill,CornerRadius=new CornerRadius(6),Padding=new Thickness(9,5,9,6),Margin=new Thickness(3,4,3,0),Child=caution});}
        var table=new Grid{Margin=new Thickness(6,12,6,0)};foreach(var size in new[]{1.5,1,1})table.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(size,GridUnitType.Star)});
        void Cell(string text,int r,int c,bool strong,Brush color){while(table.RowDefinitions.Count<=r)table.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});var t=Text(text,13,strong,color);t.Margin=new Thickness(2,3,2,3);if(c>0)t.TextAlignment=TextAlignment.Center;Grid.SetRow(t,r);Grid.SetColumn(t,c);table.Children.Add(t);}
        Cell("授業数",0,0,true,Muted);Cell("自分",0,1,true,Ink);Cell(partner,0,2,true,Ink);int line=1;
        foreach(var c in plan.Counts)
        {
            Cell(c.Title,line,0,false,Muted);
            void Change(int a,int b,int column)=>Cell(a==b?b.ToString():a+" → "+b,line,column,a!=b,a==b?Muted:Ink);
            Change(c.MeBefore,c.MeAfter,1);Change(c.PartnerBefore,c.PartnerAfter,2);line++;
        }
        p.Children.Add(table);
        var actions=new WrapPanel();var save=Primary("check","この内容で登録",()=>
        {
            try{SaveStaff(plan.Book);}catch(Exception e){Error(e);return;}
            // Both files change together: a refused timetable puts the record back.
            if(plan.InTimetable&&!Commit(plan.Data)){try{SaveStaff(before);}catch(Exception e){Error(e);}return;}
            swapPick=null;swapLast=plan.Swap.Id;swapNote=plan.InTimetable?"登録しました。自分の時間割も変わりました。":"交換の記録を登録しました。";w.Close();
        });Add(actions,save,Tool("close","やめる",w.Close));
        w.Content=FormLayout(option.Kind=="swap"?partner+"と交換":partner+"に代わってもらう",plan.InTimetable?"登録すると、自分の時間割の「"+data.GroupName(plan.Swap.GroupId)+"」も動きます。":"",p,actions);w.ShowDialog();
    }
    private Button CopySwap(LessonSwap swap)=>Tool("tasks","連絡文をコピー",()=>
    {
        try{if(!demo)Clipboard.SetText(SwapBoard.Message(swap));swapNote="連絡文をコピーしました。";swapLast=swap.Id;}catch(Exception){swapNote="コピーできませんでした。もう一度押してください。";swapLast="";}
        refreshManagement?.Invoke();
    });
    private void SwapHistory(Panel p,StaffBook book,Action<Action> modal)
    {
        if(book.Swaps.Count==0)return;
        string Last(LessonSwap s)=>string.CompareOrdinal(s.FromDate,s.ToDate)>0?s.FromDate:s.ToDate;var today=SchoolData.Iso(DateTime.Today);
        var next=book.Swaps.Where(s=>string.CompareOrdinal(Last(s),today)>=0).OrderBy(s=>s.FromDate).ThenBy(s=>s.FromPeriod).ToArray();var past=book.Swaps.Except(next).OrderByDescending(s=>s.FromDate).ToArray();
        FrameworkElement Row(LessonSwap s)
        {
            string When(string date,int period)=>ShortDay(SchoolData.ParseDate(date))+" "+period+"限";
            var row=new DockPanel();var tools=new WrapPanel();Add(tools,CopySwap(s),Tool("undo","取り消す",()=>UndoSwap(s.Id)));DockPanel.SetDock(tools,Dock.Right);row.Children.Add(tools);
            var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center};Add(text,Text(s.Label+"　"+s.PartnerName+"先生"+(s.Kind=="swap"?"と交換":"に代わってもらう"),13,true),Text(When(s.FromDate,s.FromPeriod)+(s.Kind=="swap"?"  ⇄  "+When(s.ToDate,s.ToPeriod):""),12,false,Muted));row.Children.Add(text);return CardBox(row);
        }
        var head=new WrapPanel{Margin=new Thickness(0,14,0,2)};var title=Text("登録した交換",16,true);title.VerticalAlignment=VerticalAlignment.Center;title.Margin=new Thickness(0,0,8,0);Add(head,title,Tool("printer","連絡票をExcelに保存",()=>modal(()=>ExportSwaps(next.Length>0?next:past))));p.Children.Add(head);
        foreach(var s in next)p.Children.Add(Row(s));
        if(past.Length>0){var list=new StackPanel();foreach(var s in past)list.Children.Add(Row(s));p.Children.Add(new Expander{Header="終わった交換 "+past.Length+"件",Content=list,IsExpanded=past.Any(s=>s.Id==swapLast)});}
    }
    private void UndoSwap(string id)
    {
        try
        {
            var before=ReadStaff()!;bool linked=before.Swaps.Find(s=>s.Id==id)?.GroupId!="";var undone=SwapBoard.Undo(data,before,id);SaveStaff(undone.Book);
            if(linked&&!Commit(undone.Data)){SaveStaff(before);return;}
            swapNote=linked?"取り消しました。自分の時間割も元に戻りました。":"取り消しました。";swapLast=id;
        }
        catch(Exception e){swapNote=e.Message;swapLast="";}
        refreshManagement?.Invoke();
    }
    private void ExportSwaps(LessonSwap[] swaps)
    {
        try
        {
            if(NewFile(Front(),"Excel (*.xlsx)|*.xlsx","時間割変更-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".xlsx") is not string path)return;
            PrivateRecovery.CheckExternal(path,PrivateVaultLocation.AppRoot);LessonReports.WriteXlsx(path,new[]{SwapBoard.Slip(swaps)});MessageBox.Show(Front(),"連絡票を保存しました。先生の名前が入っているので、扱いに気をつけてください。");
        }
        catch(Exception e){Error(e);}
    }
    // From a lesson on the timetable straight to its exchange.
    private void OpenSwapFor(Lesson l)
    {
        var date=SchoolData.ParseDate(l.Date);swapPick=(date,l.Period);swapWeek=date;swapMode="swap";swapNote="";
        try{if(ReadStaff() is {} book&&book.YearFrom==data.YearFrom&&new SwapBoard(data,book,DateTime.Now).WhyNotMovable(date,l.Period) is string why){swapNote=why=="この時間に自分の授業はありません。"?"時間割表では、この時間に自分の授業がありません。":why;swapLast="";}}catch(Exception){}
        if(management!=null||refreshManagement==null)OpenManagement("swap");else{managementPage="swap";refreshManagement.Invoke();}
    }
    private void ImportStaff()
    {
        if(demo){MessageBox.Show(Front(),"通常起動時に利用できます。");return;}
        var file=new OpenFileDialog{Title="全員の時間割表",Filter="Excel (*.xlsx;*.xlsm)|*.xlsx;*.xlsm",CheckFileExists=true};if(file.ShowDialog(Front())!=true)return;
        StaffSheet[] sheets;
        try{sheets=StaffImport.Read(file.FileName);}
        catch(System.IO.InvalidDataException e){Error(e);return;}
        catch(Exception){MessageBox.Show(Front(),"Excelファイルを読み取れません。Excelで開いているときは、閉じてからもう一度選んでください。");return;}
        ReviewStaff(sheets);
    }
    private static FrameworkElement WeekPreview(StaffTeacher teacher)
    {
        var days=teacher.Slots.Select(s=>s.Day).Concat(new[]{1,2,3,4,5}).Distinct().OrderBy(d=>d==0?7:d).ToArray();int last=Math.Max(4,teacher.Slots.Select(s=>s.Period).DefaultIfEmpty(0).Max());
        var grid=new Grid();for(int c=0;c<=days.Length;c++)grid.ColumnDefinitions.Add(new ColumnDefinition{Width=c==0?new GridLength(34):new GridLength(1,GridUnitType.Star)});for(int r=0;r<=last;r++)grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        void Put(string text,int r,int c,Brush fill,bool strong){var t=Text(text,11,strong);t.TextAlignment=TextAlignment.Center;t.TextTrimming=TextTrimming.CharacterEllipsis;t.TextWrapping=TextWrapping.NoWrap;var b=new Border{Child=t,Background=fill,CornerRadius=new CornerRadius(4),Margin=new Thickness(1),Padding=new Thickness(1,3,1,3),MinHeight=22};Grid.SetRow(b,r);Grid.SetColumn(b,c);grid.Children.Add(b);}
        for(int c=0;c<days.Length;c++)Put("日月火水木金土"[days[c]].ToString(),0,c+1,Brushes.Transparent,true);
        for(int r=1;r<=last;r++){Put(r.ToString(),r,0,Brushes.Transparent,true);for(int c=0;c<days.Length;c++){var s=teacher.Slots.Find(x=>x.Day==days[c]&&x.Period==r);Put(s?.Label??"",r,c+1,s?.Kind switch{null=>Paper,"lesson"=>LessonTone.Fill,"duty"=>TaskTone.Fill,_=>Line},s?.Kind=="lesson");}}
        return grid;
    }
    // Shows what was read before anything is saved: who I am, my own week, and what counts as a lesson.
    private void ReviewStaff(StaffSheet[] sheets)
    {
        StaffBook? previous=null;try{previous=ReadStaff();}catch(Exception e){Error(e);return;}
        var w=Dialog(StaffImportTitle,640,740,false);var p=new StackPanel();var used=sheets.Select(s=>s.Name).ToHashSet();int? nameColumn=null;bool shaded=true;var kinds=new Dictionary<string,string>();StaffBuild? built=null;bool filling=false;
        var status=Text("",13,true);var problem=Text("",12,false,LateTone.Accent);problem.TextWrapping=TextWrapping.Wrap;
        var me=new ComboBox{DisplayMemberPath="Label",SelectedValuePath="Id",IsEditable=false,IsTextSearchEnabled=true};var week=new ContentControl{Margin=new Thickness(0,8,0,0),HorizontalContentAlignment=HorizontalAlignment.Stretch};var others=new WrapPanel();var lessons=new WrapPanel();
        var save=Primary("check","この表を使う",()=>
        {
            if(built==null||me.SelectedValue is not string id){problem.Text="自分の名前を選んでください。";me.Focus();return;}
            built.Book.MeId=id;try{SaveStaff(built.Book);}catch(Exception e){Error(e);return;}
            swapPick=null;swapWeek=null;swapNote="";w.Close();
        });
        void ShowMe(){week.Content=built?.Book.Teachers.Find(t=>t.Id==me.SelectedValue as string) is {} t?WeekPreview(t):null;if(week.Content!=null)problem.Text="";}
        void Build()
        {
            var name=built?.Book.Teachers.Find(t=>t.Id==me.SelectedValue as string)?.Name;filling=true;
            try
            {
                built=StaffImport.Build(sheets.Where(s=>used.Contains(s.Name)).ToArray(),data.YearFrom,nameColumn,shaded,kinds,previous);var teachers=built.Book.Teachers;
                me.ItemsSource=teachers.Select(t=>new Choice(t.Id,t.Name+(t.Subject==""?"":"（"+t.Subject+"）"))).ToArray();
                me.SelectedValue=teachers.Find(t=>t.Name==name)?.Id??(built.Book.MeId==""?null:built.Book.MeId);
                status.Text=$"{teachers.Count}人の時間割を読み取りました。";problem.Text=built.Notes.Count==0?"":string.Join("\n",built.Notes.Take(5))+(built.Notes.Count>5?"\nほか"+(built.Notes.Count-5)+"件":"");
                others.Children.Clear();lessons.Children.Clear();
                foreach(var group in teachers.SelectMany(t=>t.Slots).Where(s=>s.Label!="").GroupBy(s=>s.Label).OrderBy(g=>g.Key,StringComparer.Ordinal))
                {
                    bool lesson=group.First().Kind=="lesson";var text=group.Key;var chip=WidgetButton(Text(text,12),(lesson?"授業から外す ":"授業として数える ")+text,()=>{kinds[text]=lesson?"duty":"lesson";Build();});chip.Margin=new Thickness(2);chip.Background=lesson?LessonTone.Fill:TaskTone.Fill;(lesson?lessons:others).Children.Add(chip);
                }
                if(others.Children.Count==0)others.Children.Add(Text("ありません",12,false,Muted));save.IsEnabled=true;
            }
            catch(Exception e){built=null;me.ItemsSource=null;others.Children.Clear();lessons.Children.Clear();status.Text="このままでは使えません。";problem.Text=e is System.IO.InvalidDataException?e.Message:"時間割表を読み取れません。";save.IsEnabled=false;}
            filling=false;ShowMe();
        }
        me.SelectionChanged+=(_,_)=>{if(!filling)ShowMe();};
        Add(p,status,problem);
        if(sheets.Length>1)
        {
            var pages=new WrapPanel{Margin=new Thickness(0,8,0,0)};pages.Children.Add(Text("使うシート  ",12,true));
            foreach(var s in sheets){var box=new CheckBox{Content=s.Name+"（"+s.Rows.Count(r=>r.Left.ContainsKey(s.NameColumn))+"人）",IsChecked=true,Margin=new Thickness(0,0,14,4)};AutomationProperties.SetName(box,"シート "+s.Name);box.Click+=(_,_)=>{if(box.IsChecked==true)used.Add(s.Name);else used.Remove(s.Name);Build();};pages.Children.Add(box);}
            p.Children.Add(pages);
        }
        Field(p,"自分の名前",me);p.Children.Add(week);
        Add(p,Text("授業に数えないもの（押すと授業に変わります）",12,true),others);((FrameworkElement)p.Children[^2]).Margin=new Thickness(0,12,0,2);
        var details=new StackPanel();
        if(sheets.Any(s=>s.LeftColumns.Count>1))
        {
            var columns=sheets.SelectMany(s=>s.LeftColumns).Distinct().Order().Select(c=>new Choice(c.ToString(),LessonReports.ExcelColumn(c)+"列"+(c==sheets[0].NameColumn?"（自動）":""))).ToArray();
            var column=new ComboBox{ItemsSource=columns,DisplayMemberPath="Label",SelectedValuePath="Id",SelectedValue=sheets[0].NameColumn.ToString()};column.SelectionChanged+=(_,_)=>{nameColumn=int.Parse((string)column.SelectedValue);Build();};Field(details,"名前の列",column);
        }
        int grey=sheets.Sum(s=>s.Rows.Sum(r=>r.Shaded.Count));if(grey>0){var box=new CheckBox{Content=$"色を塗った空きコマは、授業を入れられない時間にする（{grey}コマ）",IsChecked=true,Margin=new Thickness(0,10,0,4)};AutomationProperties.SetName(box,"色を塗った空きコマ");box.Click+=(_,_)=>{shaded=box.IsChecked==true;Build();};details.Children.Add(box);}
        Add(details,Text("授業として数えるもの（押すと外れます）",12,true),lessons);p.Children.Add(new Expander{Header="読み取り方を直す",Content=details,Margin=new Thickness(0,10,0,0)});
        Build();var actions=new WrapPanel();Add(actions,save,Tool("close","やめる",w.Close));w.Content=FormLayout(StaffImportTitle,"自分の1週間が合っているか確かめてください。",p,actions);w.ShowDialog();
    }
    private void ChooseMe(StaffBook book)
    {
        var w=Dialog("自分の名前",420,520);var p=new StackPanel();var me=new ComboBox{ItemsSource=book.Teachers.Select(t=>new Choice(t.Id,t.Name+(t.Subject==""?"":"（"+t.Subject+"）"))).ToArray(),DisplayMemberPath="Label",SelectedValuePath="Id",SelectedValue=book.MeId};
        var week=new ContentControl{Margin=new Thickness(0,8,0,0),HorizontalContentAlignment=HorizontalAlignment.Stretch};void Show()=>week.Content=WeekPreview(book.Teachers.Single(t=>t.Id==(string)me.SelectedValue));me.SelectionChanged+=(_,_)=>Show();Show();
        Field(p,"自分の名前",me);p.Children.Add(week);var actions=new WrapPanel();
        Add(actions,Primary("save","保存",()=>
        {
            var id=(string)me.SelectedValue;if(id==book.MeId){w.Close();return;}
            if(book.Swaps.Count>0){MessageBox.Show(w,"登録した交換があります。先に取り消してから、名前を変えてください。",w.Title);return;}
            var next=book.Clone();next.MeId=id;try{SaveStaff(next);}catch(Exception e){Error(e);return;}swapPick=null;w.Close();
        }),Tool("close","やめる",w.Close));w.Content=FormLayout("自分の名前","",p,actions);w.ShowDialog();
    }
}
