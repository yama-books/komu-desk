namespace KomuDesk.Core;

// Cells copied from Excel. A cell that holds a line break, a tab or a quote arrives inside quotes.
public static class PastedTable
{
    public static string[][] Read(string text)
    {
        if(text.StartsWith('\uFEFF'))text=text[1..];
        var rows=new List<string[]>();var row=new List<string>();int i=0;
        while(true)
        {
            string cell;
            if(i<text.Length&&text[i]=='"'&&Quoted(text,i) is {} quoted){cell=quoted.Value;i=quoted.Next;}
            else{int end=i;while(end<text.Length&&text[end] is not ('\t' or '\r' or '\n'))end++;cell=text[i..end];i=end;}
            row.Add(cell);
            if(i<text.Length&&text[i]=='\t'){i++;continue;}
            rows.Add(row.ToArray());row.Clear();
            if(i>=text.Length)break;
            i+=text[i]=='\r'&&i+1<text.Length&&text[i+1]=='\n'?2:1;
        }
        // Excel ends the copied range with a line break; that is not another row.
        while(rows.Count>0&&rows[^1] is [""])rows.RemoveAt(rows.Count-1);
        return rows.ToArray();
    }
    // One line for names and labels: a line break inside a cell becomes a space.
    public static string OneLine(string cell)=>string.Join(' ',cell.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries));
    // A quote that never closes at the end of a cell was typed by a person and stays as it is.
    private static (string Value,int Next)? Quoted(string text,int start)
    {
        var value=new System.Text.StringBuilder();
        for(int i=start+1;i<text.Length;i++)
        {
            if(text[i]!='"'){value.Append(text[i]);continue;}
            if(i+1<text.Length&&text[i+1]=='"'){value.Append('"');i++;continue;}
            return i+1==text.Length||text[i+1] is '\t' or '\r' or '\n'?(value.ToString(),i+1):null;
        }
        return null;
    }
}
