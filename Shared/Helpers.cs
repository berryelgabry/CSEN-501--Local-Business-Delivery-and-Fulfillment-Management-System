using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;
using System.Data;

// ---------- DB access (everyone uses this) ----------
// Exec:   procedures -> returns the return code
//         int rc = db.Exec("Issue_Voucher", new { customer_id = 5, promo_code = "X", ... });
// Scalar: functions returning one value
// Query:  views / table functions -> list of rows
//         db.Query("SELECT * FROM dbo.h_AdminProfile(@id)", new { id = UserId });
// Property names of the anonymous object = parameter names (without @).
// Dates: pass DateTime, not DateOnly.
public class Db
{
    private readonly string _cs;
    public Db(IConfiguration cfg) => _cs = cfg.GetConnectionString("Default")!;

    static void AddParams(SqlCommand cmd, object? p)
    {
        if (p == null) return;
        foreach (var prop in p.GetType().GetProperties())
            cmd.Parameters.AddWithValue("@" + prop.Name, prop.GetValue(p) ?? DBNull.Value);
    }

    public int Exec(string proc, object? p = null)
    {
        using var con = new SqlConnection(_cs);
        using var cmd = new SqlCommand(proc, con) { CommandType = CommandType.StoredProcedure };
        AddParams(cmd, p);
        var rv = cmd.Parameters.Add("@rv", SqlDbType.Int);
        rv.Direction = ParameterDirection.ReturnValue;
        con.Open();
        cmd.ExecuteNonQuery();
        return (int)rv.Value;
    }

    public object? Scalar(string sql, object? p = null)
    {
        using var con = new SqlConnection(_cs);
        using var cmd = new SqlCommand(sql, con);
        AddParams(cmd, p);
        con.Open();
        var r = cmd.ExecuteScalar();
        return r == DBNull.Value ? null : r;
    }

    public List<Dictionary<string, object?>> Query(string sql, object? p = null)
    {
        var rows = new List<Dictionary<string, object?>>();
        using var con = new SqlConnection(_cs);
        using var cmd = new SqlCommand(sql, con);
        AddParams(cmd, p);
        con.Open();
        using var rd = cmd.ExecuteReader();
        while (rd.Read())
        {
            var row = new Dictionary<string, object?>();
            for (int i = 0; i < rd.FieldCount; i++)
                row[rd.GetName(i)] = rd.IsDBNull(i) ? null : rd.GetValue(i);
            rows.Add(row);
        }
        return rows;
    }
}

// ---------- Return-code messages (Table 3.1) ----------
// Msg.For(rc, "Voucher issued.", (-2, "This promo code already exists. Choose another code."))
public static class Msg
{
    public static string For(int rc, string ok, params (int code, string text)[] custom)
    {
        foreach (var c in custom) if (c.code == rc) return c.text;
        return rc switch
        {
            0 => ok,
            -1 => "Some of the information is invalid. Check the fields and try again.",
            -2 => "This already exists. Choose a different value.",
            -3 => "You are not allowed to do this. Contact support.",
            -4 => "This can't be done in its current status.",
            -5 => "This business does not deliver to your active address. Change your active address or choose another business.",
            -6 => "You can order at most 10 of one product. Lower the quantity.",
            -7 => "Your wallet balance is not enough. Choose Cash or Card.",
            -8 => "No rider is available in your zone right now. Try again in a few minutes.",
            -9 => "Nothing to process. Add products to your cart first.",
            _ => "Something went wrong. Please try again."
        };
    }
}

// ---------- Validation ----------
public static class Val
{
    public static bool Phone(string? s) => s != null && s.Length == 11 && s.All(char.IsDigit);
    public static bool Card(string? s) => s != null && s.Length == 16 && s.All(char.IsDigit);
}

// ---------- Page guard ----------
// Every protected page inherits this:
//   public class IndexModel : GuardedPage { protected override string Role => "Customer"; ... }
// Roles: "Admin", "Partner", "Rider", "Customer". UserId = the signed-in user (never typed by the user).
public abstract class GuardedPage : PageModel
{
    protected abstract string Role { get; }
    public int UserId => HttpContext.Session.GetInt32("userId") ?? 0;

    public override void OnPageHandlerExecuting(PageHandlerExecutingContext context)
    {
        if (HttpContext.Session.GetString("role") != Role)
            context.Result = new RedirectToPageResult("/Index");
        base.OnPageHandlerExecuting(context);
    }

    // Shows a green or red message at the top of the next page
    protected void Flash(int rc, string ok, params (int, string)[] custom)
        => TempData[rc == 0 ? "ok" : "err"] = Msg.For(rc, ok, custom);
}