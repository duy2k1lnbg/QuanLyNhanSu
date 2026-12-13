using System;
using System.Data.Common;
using System.Data.Entity.Infrastructure.Interception;
using System.Text.RegularExpressions;

namespace HRMS.Tests
{
    /// <summary>
    /// QLNhanSu.edmx ghi cứng Schema="HR" cho mọi entity set, nên truy vấn LINQ của EF luôn sinh "HR"."TB_..."
    /// kể cả khi đăng nhập bằng schema kiểm thử. Interceptor này (chỉ dùng trong test, chỉ bật sau khi
    /// TestTargetGuard xác nhận đang ở schema kiểm thử) đổi tiền tố "HR". thành schema kiểm thử để EF đọc/ghi
    /// đúng HR_TEST thay vì dữ liệu thật. SQL thô (Database.SqlQuery không tiền tố) không bị ảnh hưởng.
    /// </summary>
    public sealed class EfSchemaRedirect : IDbCommandInterceptor
    {
        private static readonly object Gate = new object();
        private static EfSchemaRedirect _installed;

        private readonly Regex _pattern;
        private readonly string _replacement;

        public string LiveSchema { get; }
        public string TestSchema { get; }

        private EfSchemaRedirect(string liveSchema, string testSchema)
        {
            LiveSchema = liveSchema;
            TestSchema = testSchema;
            _pattern = new Regex("(?<![A-Za-z0-9_$#])\"" + Regex.Escape(liveSchema) + "\"\\.", RegexOptions.Compiled);
            _replacement = "\"" + testSchema + "\".";
        }

        /// <summary>Đăng ký một lần cho cả tiến trình test. Từ chối nếu schema kiểm thử trùng schema thật.</summary>
        public static void Install(string liveSchema, string testSchema)
        {
            if (string.IsNullOrWhiteSpace(liveSchema) || string.IsNullOrWhiteSpace(testSchema))
                throw new ArgumentException("Thiếu tên schema.");
            liveSchema = liveSchema.Trim().ToUpperInvariant();
            testSchema = testSchema.Trim().ToUpperInvariant();
            if (liveSchema == testSchema) return;
            lock (Gate)
            {
                if (_installed != null)
                {
                    if (_installed.TestSchema != testSchema)
                        throw new InvalidOperationException($"Đã chuyển hướng EF sang {_installed.TestSchema}, không thể đổi sang {testSchema} trong cùng tiến trình.");
                    return;
                }
                _installed = new EfSchemaRedirect(liveSchema, testSchema);
                DbInterception.Add(_installed);
            }
        }

        public static bool IsInstalled => _installed != null;

        /// <summary>Đổi tiền tố schema thật thành schema kiểm thử (tách riêng để test được).</summary>
        public string Rewrite(string sql) => string.IsNullOrEmpty(sql) ? sql : _pattern.Replace(sql, _replacement);

        public static string RewriteForTest(string liveSchema, string testSchema, string sql) =>
            new EfSchemaRedirect(liveSchema, testSchema).Rewrite(sql);

        private void Apply(DbCommand command)
        {
            if (command != null) command.CommandText = Rewrite(command.CommandText);
        }

        public void NonQueryExecuting(DbCommand command, DbCommandInterceptionContext<int> interceptionContext) => Apply(command);
        public void NonQueryExecuted(DbCommand command, DbCommandInterceptionContext<int> interceptionContext) { }
        public void ReaderExecuting(DbCommand command, DbCommandInterceptionContext<DbDataReader> interceptionContext) => Apply(command);
        public void ReaderExecuted(DbCommand command, DbCommandInterceptionContext<DbDataReader> interceptionContext) { }
        public void ScalarExecuting(DbCommand command, DbCommandInterceptionContext<object> interceptionContext) => Apply(command);
        public void ScalarExecuted(DbCommand command, DbCommandInterceptionContext<object> interceptionContext) { }
    }
}
