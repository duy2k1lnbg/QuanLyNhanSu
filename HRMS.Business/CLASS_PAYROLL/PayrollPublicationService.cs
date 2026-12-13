using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Bu.CLASS_SECURITY;
using Bu.CLASS_SYSTEM;
using DA;
using Newtonsoft.Json;
using Oracle.ManagedDataAccess.Client;

namespace Bu.CLASS_PAYROLL
{
    public sealed class PayrollPublicationBlockerItem
    {
        public decimal IdBl { get; set; }
        public decimal Manv { get; set; }
        public string HoTen { get; set; }
        public string Reason { get; set; }
        public DateTime? CalculatedAt { get; set; }
    }
    public sealed class PayrollPublicationBlockerDetail
    {
        public string Code { get; set; }
        public int AffectedCount { get; set; }
        public DateTime? ReferenceTime { get; set; }
        public string Summary { get; set; }
        public string Guidance { get; set; }
        public List<PayrollPublicationBlockerItem> Employees { get; set; } = new List<PayrollPublicationBlockerItem>();
    }
    public sealed class PayrollPublicationReview
    {
        public int Period { get; set; }
        public int Total { get; set; }
        public int Pending { get; set; }
        public int Published { get; set; }
        public int LegacyPending { get; set; }
        public int NegativeNetCount { get; set; }
        public bool PeriodLocked { get; set; }
        public bool HasPermission { get; set; }
        public bool CanPublish { get; set; }
        public bool CanRevoke { get; set; } // Compatibility only: publication cannot be revoked.
        public bool Frozen { get; set; }
        public string Stamp { get; set; }
        public List<string> BlockerCodes { get; set; } = new List<string>();
        public List<PayrollPublicationBlockerDetail> BlockerDetails { get; set; } = new List<PayrollPublicationBlockerDetail>();
        public List<PayrollPublicationBlockerItem> NegativeNetEmployees { get; set; } = new List<PayrollPublicationBlockerItem>();
    }
    public sealed class PayrollPublicationCommand
    {
        public string ExpectedStamp { get; set; }
        public string Reason { get; set; }
        public bool ConfirmLegacy { get; set; }
    }
    public sealed class PayrollPublicationChange
    {
        public int Period { get; set; }
        public int Changed { get; set; }
    }
    public sealed class PayrollPublicationRow
    {
        public decimal IDBL { get; set; }
        public decimal MANV { get; set; }
        public string HOTEN { get; set; }
        public decimal? IDCTY { get; set; }
        public decimal LEGACY { get; set; }
        public string STATUS { get; set; }
        public string PAYMENT { get; set; }
        public decimal? RUN_ID { get; set; }
        public string RUN_STATUS { get; set; }
        public decimal? RUN_ERRORS { get; set; }
        public DateTime? CALCULATED_AT { get; set; }
        public decimal? GROSS { get; set; }
        public decimal? NET { get; set; }
        public decimal INSURANCE { get; set; }
        public decimal UNION_FEE { get; set; }
        public decimal ADVANCE { get; set; }
        public decimal TAX { get; set; }
        public decimal OTHER { get; set; }
        public decimal REFUND { get; set; }
        public decimal SOURCES { get; set; }
        public decimal STALE { get; set; }
        public decimal? INPUT_AT_CALC { get; set; }
        public decimal? PUBLISH_AT_CALC { get; set; }
        public decimal CURRENT_INPUT { get; set; }
        public decimal CURRENT_PUBLISH { get; set; }
        public bool IsLegacy => LEGACY == 1 || STATUS == "LEGACY_READONLY";
        public bool IsPublished => PayrollPublicationHelper.IsStatusPublished(STATUS);
        public bool PaymentStarted => STATUS == "PAID" || STATUS == "DA_CHI_TRA" ||
            new[] {"PAID","DA_CHI_TRA","DANG_CHI_TRA"}.Contains(PAYMENT);
    }
    public sealed class PayrollPublicationService
    {
        public const string Capability = "F_CC_CONGBO_LUONG";
        private sealed class Actor { public decimal Id; public string Name; public string Channel; public decimal? Company; public bool Edit; }
        private static Actor Authorize(MyEntities db, decimal id, string channel, bool write)
        {
            var ch=AppChannels.Normalize(channel);
            if(ch!=AppChannels.Desktop && ch!=AppChannels.Web) throw new UnauthorizedAccessException("Công bố lương chỉ dành cho PC và Web quản trị.");
            var user=db.TB_SYS_USER.SingleOrDefault(u=>u.IDUSER==id);
            if(user==null || user.DISABLED==1 || user.ISGROUP==1) throw new UnauthorizedAccessException("Phiên quản trị không hợp lệ.");
            var rights=new ChannelPermissionResolver();
            if(!rights.CanExecuteAction(db,id,ch,"F_CC_BANGLUONG",ChannelAction.View,user.USERNAME)) throw new UnauthorizedAccessException("Bạn không có quyền xem bảng lương.");
            bool edit=rights.CanExecuteAction(db,id,ch,Capability,ChannelAction.Edit,user.USERNAME);
            if(write && !edit) throw new UnauthorizedAccessException("Cần quyền Công bố lương: Sửa trên nền tảng đang sử dụng.");
            decimal? company=null;
            if(!string.Equals(user.USERNAME,"ADMIN",StringComparison.OrdinalIgnoreCase)) {
                decimal value;
                if(!decimal.TryParse(user.MACTY,out value) || value<=0) throw new UnauthorizedAccessException("Tài khoản quản trị cần phạm vi công ty rõ ràng.");
                company=value;
            }
            return new Actor {Id=id,Name=user.USERNAME,Channel=ch,Company=company,Edit=edit};
        }
        private static OracleConnection Open(string connectionString)
        {
            var conn=new OracleConnection(connectionString);conn.Open();return conn;
        }
        private static void ValidatePeriod(int period)
        {
            if(!PayrollReadinessService.IsValidPeriod(period)) throw new ArgumentException("Kỳ công không hợp lệ.");
        }
        public PayrollPublicationReview Review(int period,decimal actorId,string channel)
        {
            ValidatePeriod(period);
            using(var db=new MyEntities()) {
                string connectionString=Bu.CLASS_CHAMCONG.AttendanceCalculationHelper.GetStoreConnectionString(db);
                var actor=Authorize(db,actorId,channel,false);
                using(var conn=Open(connectionString)) return ReadReview(conn,null,period,actor);
            }
        }
        public PayrollPublicationChange Publish(int period,decimal actorId,string channel,PayrollPublicationCommand command)
        { return Change(period,actorId,channel,command,false); }
        public PayrollPublicationChange Revoke(int period,decimal actorId,string channel,PayrollPublicationCommand command)
        { ValidatePeriod(period); using(var db=new MyEntities()) Authorize(db,actorId,channel,true); throw new BusinessException("PAYROLL_FROZEN",ErrorHelper.PayrollFrozenMessage); }
        private PayrollPublicationChange Change(int period,decimal actorId,string channel,PayrollPublicationCommand command,bool revoke)
        {
            ValidatePeriod(period);
            if(command==null || string.IsNullOrWhiteSpace(command.ExpectedStamp) || string.IsNullOrWhiteSpace(command.Reason) || command.Reason.Trim().Length<5 || command.Reason.Length>1000)
                throw new ArgumentException("Nhập căn cứ công bố từ 5 đến 1000 ký tự.");
            using(var db=new MyEntities()) {
                string connectionString=Bu.CLASS_CHAMCONG.AttendanceCalculationHelper.GetStoreConnectionString(db);
                var actor=Authorize(db,actorId,channel,true);
                using(var conn=Open(connectionString)) using(var tx=conn.BeginTransaction()) {
                    Scalar(conn,tx,"SELECT IDUSER FROM TB_SYS_USER WHERE IDUSER=:p0 FOR UPDATE",actorId);
                    actor=Authorize(db,actorId,channel,true);
                    var result=Apply(conn,tx,period,actor,command,revoke);tx.Commit();return result;
                }
            }
        }
        private static object Scalar(OracleConnection conn,OracleTransaction tx,string sql,params object[] values)
        {
            using(var cmd=new OracleCommand(sql,conn)){cmd.Transaction=tx;cmd.BindByName=true;for(int i=0;i<values.Length;i++)cmd.Parameters.Add("p"+i,values[i]??DBNull.Value);return cmd.ExecuteScalar();}
        }
        private static List<PayrollPublicationRow> ReadRows(OracleConnection conn,OracleTransaction tx,int period,Actor actor)
        {
            string payment=Convert.ToString(Scalar(conn,tx,"SELECT MIN(COLUMN_NAME) FROM ALL_TAB_COLUMNS WHERE OWNER='HR' AND TABLE_NAME='TB_BANGLUONG' AND COLUMN_NAME IN ('TRANGTHAI_CHITRA','TRANG_THAI_CHI_TRA')"));
            string paymentSql=string.IsNullOrEmpty(payment)?"CAST(NULL AS NVARCHAR2(30))":"b."+payment;
            string sql=@"SELECT b.IDBL,b.MANV,n.HOTEN,n.IDCTY,NVL(b.IS_LEGACY,0) LEGACY,
                NVL(b.TRANG_THAI,'DRAFT') STATUS,"+paymentSql+@" PAYMENT,b.RUN_ID,r.STATUS RUN_STATUS,r.ERROR_COUNT RUN_ERRORS,b.CALCULATED_AT,b.CONG_INPUT_REV_AT_CALC INPUT_AT_CALC,b.CONG_PUBLISH_REV_AT_CALC PUBLISH_AT_CALC,
                NVL(k.CONG_INPUT_REV,0) CURRENT_INPUT,NVL(k.CONG_PUBLISH_REV,0) CURRENT_PUBLISH,
                b.TONG_CONG GROSS,b.THUC_LINH NET,NVL(b.TIEN_BHXH_TRICH,0) INSURANCE,NVL(b.TIEN_CONG_DOAN,0) UNION_FEE,
                NVL(b.TIEN_TAMUNG,0) ADVANCE,NVL(b.THUE_TNCN,0) TAX,NVL(b.KHOAN_TRU_KHAC,0) OTHER,NVL(b.HOAN_THUE,0) REFUND,
                (SELECT COUNT(*) FROM TB_BANGLUONG_CT c JOIN TB_BANGLUONG_CT_SOURCE s ON s.IDBLCT=c.IDBLCT
                    WHERE c.IDBL=b.IDBL AND s.SOURCE_BCCT_ID IS NOT NULL) SOURCES,
                (SELECT COUNT(*) FROM TB_BANGLUONG_CT c JOIN TB_BANGLUONG_CT_SOURCE s ON s.IDBLCT=c.IDBLCT
                    LEFT JOIN TB_BANGCONG_CHITIET d ON d.IDBANGCONGCT=s.SOURCE_BCCT_ID
                    LEFT JOIN TB_CHAMCONG_LANTINH a ON a.IDLANTINH=d.LANTINH_ID_HIENHANH
                    WHERE c.IDBL=b.IDBL AND s.SOURCE_BCCT_ID IS NOT NULL AND
                    (d.IDBANGCONGCT IS NULL OR NVL(d.DU_DIEUKIEN_CHOT,0)<>1 OR a.IDLANTINH IS NULL OR
                     NVL(a.INPUT_REV,-1)<>NVL(k.CONG_INPUT_REV,0))) STALE
                FROM TB_BANGLUONG b JOIN TB_NHANVIEN n ON n.MANV=b.MANV JOIN TB_KYCONG k ON k.MAKYCONG=b.MAKYCONG
                LEFT JOIN TB_PAYROLL_CALCULATION_RUN r ON r.RUN_ID=b.RUN_ID
                WHERE b.MAKYCONG=:p0 AND (:p1 IS NULL OR n.IDCTY=:p1) ORDER BY b.IDBL";
            var rows=new List<PayrollPublicationRow>();
            using(var cmd=new OracleCommand(sql,conn)){
                cmd.Transaction=tx;cmd.BindByName=true;cmd.Parameters.Add("p0",period);cmd.Parameters.Add("p1",actor.Company.HasValue?(object)actor.Company.Value:DBNull.Value);
                using(var reader=cmd.ExecuteReader())while(reader.Read()){
                    var row=new PayrollPublicationRow();
                    foreach(var property in typeof(PayrollPublicationRow).GetProperties().Where(p=>p.CanWrite)){
                        object value=reader[property.Name];if(value==DBNull.Value)continue;
                        var type=Nullable.GetUnderlyingType(property.PropertyType)??property.PropertyType;
                        property.SetValue(row,Convert.ChangeType(value,type),null);
                    }
                    row.STATUS=row.STATUS.Trim().ToUpperInvariant();row.PAYMENT=row.PAYMENT?.Trim().ToUpperInvariant();rows.Add(row);
                }
            }return rows;
        }
        private const int MaxBlockerEmployees = 20;

        private static string FormatEmployeeIdPreview(IList<PayrollPublicationRow> matched, int maxInline = 10)
        {
            if (matched == null || matched.Count == 0) return "";
            var ids = matched.Select(r => r.MANV.ToString("0")).Distinct().ToList();
            string shown = string.Join(", ", ids.Take(maxInline));
            if (ids.Count > maxInline) shown += $", … (+{ids.Count - maxInline})";
            return $"({shown})";
        }

        private static PayrollPublicationBlockerDetail BuildBlockerDetail(
            string code,
            IList<PayrollPublicationRow> matched,
            Func<PayrollPublicationRow, string> reasonSelector,
            string summary,
            string guidance,
            DateTime? referenceTime = null)
        {
            var list = matched ?? new List<PayrollPublicationRow>();
            return new PayrollPublicationBlockerDetail
            {
                Code = code,
                AffectedCount = list.Count,
                ReferenceTime = referenceTime,
                Summary = summary,
                Guidance = guidance,
                Employees = list.Take(MaxBlockerEmployees).Select(r => new PayrollPublicationBlockerItem
                {
                    IdBl = r.IDBL,
                    Manv = r.MANV,
                    HoTen = r.HOTEN ?? "",
                    CalculatedAt = r.CALCULATED_AT,
                    Reason = reasonSelector(r)
                }).ToList()
            };
        }

        private static string DescribeCalcIssue(PayrollPublicationRow r)
        {
            var reasons = new List<string>();
            if (r.STATUS != "CALCULATED") reasons.Add($"trạng thái hiện tại '{r.STATUS}' (cần CALCULATED)");
            if (!r.RUN_ID.HasValue) reasons.Add("thiếu mã lần tính (RUN_ID)");
            else if (r.RUN_STATUS != "SUCCESS" || r.RUN_ERRORS != 0) reasons.Add($"lần tính #{r.RUN_ID:0} trạng thái '{r.RUN_STATUS}' ({r.RUN_ERRORS ?? 0:0} lỗi)");
            if (!r.CALCULATED_AT.HasValue) reasons.Add("chưa có thời điểm tính lương");
            if (r.SOURCES <= 0) reasons.Add("thiếu dữ liệu nguồn công chi tiết");
            if (!r.INPUT_AT_CALC.HasValue || !r.PUBLISH_AT_CALC.HasValue) reasons.Add("thiếu phiên bản công tại thời điểm tính");
            return reasons.Count > 0 ? string.Join("; ", reasons) : "Chưa có kết quả tính lương hợp lệ.";
        }

        private static string DescribeInputChanged(PayrollPublicationRow r)
        {
            var reasons = new List<string>();
            if (r.STALE > 0) reasons.Add($"{r.STALE:0} ngày nguồn công đã thay đổi/chưa đủ điều kiện chốt");
            if (r.STATUS == "CAN_TINH_LAI") reasons.Add("phiếu đang đánh dấu CAN_TINH_LAI");
            if (r.INPUT_AT_CALC.HasValue && r.INPUT_AT_CALC != r.CURRENT_INPUT) reasons.Add($"phiên bản đầu vào công đổi ({r.INPUT_AT_CALC:0} → {r.CURRENT_INPUT:0})");
            if (r.PUBLISH_AT_CALC.HasValue && r.PUBLISH_AT_CALC != r.CURRENT_PUBLISH) reasons.Add($"phiên bản công bố công đổi ({r.PUBLISH_AT_CALC:0} → {r.CURRENT_PUBLISH:0})");
            string calcTime = r.CALCULATED_AT.HasValue ? $" (tính lúc {r.CALCULATED_AT.Value:HH:mm dd/MM/yyyy})" : "";
            return (reasons.Count > 0 ? string.Join("; ", reasons) : "Dữ liệu công/hồ sơ thay đổi sau khi tính lương") + calcTime;
        }

        private static string DescribeInvalidTotals(PayrollPublicationRow r)
        {
            if (!r.GROSS.HasValue || !r.NET.HasValue) return "Thiếu Tổng thu nhập hoặc Thực lĩnh.";
            if (r.GROSS.Value < 0) return $"Tổng thu nhập âm ({r.GROSS.Value:N0} đ).";
            decimal expected = r.GROSS.Value - r.INSURANCE - r.UNION_FEE - r.ADVANCE - r.TAX - r.OTHER + r.REFUND;
            decimal diff = r.NET.Value - expected;
            return $"Thực lĩnh {r.NET.Value:N0} đ không khớp Tổng thu nhập − Khấu trừ = {expected:N0} đ (lệch {diff:N0} đ).";
        }

        private static PayrollPublicationReview BuildReview(int period,bool locked,bool permission,List<PayrollPublicationRow> rows)
        {
            string periodText = $"{period % 100:00}/{period / 100}";
            var pending=rows.Where(r=>!r.IsPublished).ToList();
            var negativeNet = rows.Where(r => r.NET.HasValue && r.NET.Value < 0).ToList();
            var review=new PayrollPublicationReview {Period=period,PeriodLocked=locked,HasPermission=permission,Total=rows.Count,
                Published=rows.Count(r=>r.IsPublished),Pending=pending.Count,LegacyPending=pending.Count(r=>r.IsLegacy),
                NegativeNetCount=negativeNet.Count,
                NegativeNetEmployees=negativeNet.Take(MaxBlockerEmployees).Select(r=>new PayrollPublicationBlockerItem {
                    IdBl=r.IDBL, Manv=r.MANV, HoTen=r.HOTEN ?? "", CalculatedAt=r.CALCULATED_AT,
                    Reason=$"Thực lĩnh âm {r.NET.Value:N0} đ (tạm ứng: {r.ADVANCE:N0} đ, khấu trừ khác: {r.OTHER:N0} đ)."
                }).ToList()};

            if(rows.Count==0) {
                review.BlockerCodes.Add("EMPTY_PAYROLL");
                review.BlockerDetails.Add(new PayrollPublicationBlockerDetail {
                    Code="EMPTY_PAYROLL", AffectedCount=0,
                    Summary=$"Kỳ {periodText} chưa có phiếu lương nào.",
                    Guidance=$"Chưa có bảng lương cho kỳ {periodText}. Mở Bảng lương trên PC và chạy Tính lương trước khi công bố."
                });
            }

            var modernPending = pending.Where(r => !r.IsLegacy).ToList();
            if(modernPending.Count > 0 && !locked) {
                review.BlockerCodes.Add("LOCK_PERIOD");
                review.BlockerDetails.Add(BuildBlockerDetail(
                    "LOCK_PERIOD",
                    modernPending,
                    r => $"Kỳ {periodText} chưa khóa sổ bảng công.",
                    $"Kỳ {periodText} chưa khóa sổ bảng công ({modernPending.Count} phiếu chưa công bố).",
                    $"Kỳ {periodText} đang có {modernPending.Count} phiếu chờ công bố nhưng bảng công chưa khóa sổ. Mở Bảng công → Khóa sổ kỳ {periodText} rồi quay lại công bố."));
            }

            var calcRequired = modernPending.Where(r => r.STATUS!="CALCULATED" || !r.RUN_ID.HasValue || r.RUN_STATUS!="SUCCESS" || r.RUN_ERRORS!=0 || !r.CALCULATED_AT.HasValue || r.SOURCES<=0 || !r.INPUT_AT_CALC.HasValue || !r.PUBLISH_AT_CALC.HasValue).ToList();
            if(calcRequired.Count > 0) {
                review.BlockerCodes.Add("CALCULATION_REQUIRED");
                string ids = FormatEmployeeIdPreview(calcRequired);
                review.BlockerDetails.Add(BuildBlockerDetail(
                    "CALCULATION_REQUIRED",
                    calcRequired,
                    DescribeCalcIssue,
                    $"{calcRequired.Count} phiếu {ids} chưa có kết quả tính lương hợp lệ.",
                    $"{calcRequired.Count} NV {ids} chưa có kết quả tính lương/nguồn công hợp lệ. Mở Bảng lương trên PC → chạy lại Tính lương cho kỳ {periodText}."));
            }

            var inputChanged = modernPending.Where(r => r.STALE>0 || r.STATUS=="CAN_TINH_LAI" || (r.INPUT_AT_CALC.HasValue && r.INPUT_AT_CALC!=r.CURRENT_INPUT) || (r.PUBLISH_AT_CALC.HasValue && r.PUBLISH_AT_CALC!=r.CURRENT_PUBLISH)).ToList();
            if(inputChanged.Count > 0) {
                review.BlockerCodes.Add("INPUT_CHANGED");
                DateTime? latestCalc = inputChanged.Where(r => r.CALCULATED_AT.HasValue).Select(r => r.CALCULATED_AT).OrderByDescending(d => d).FirstOrDefault();
                string timePart = latestCalc.HasValue ? $" lúc {latestCalc.Value:HH:mm}" : "";
                string ids = FormatEmployeeIdPreview(inputChanged);
                review.BlockerDetails.Add(BuildBlockerDetail(
                    "INPUT_CHANGED",
                    inputChanged,
                    DescribeInputChanged,
                    $"Công của {inputChanged.Count} NV {ids} đổi sau khi tính lương{timePart}.",
                    $"Công của {inputChanged.Count} NV {ids} đổi sau khi tính lương{timePart}. Công bố lại công rồi mở Bảng lương để tính lại cho {inputChanged.Count} nhân viên này.",
                    latestCalc));
            }

            var invalidTotals = pending.Where(r => !r.GROSS.HasValue || !r.NET.HasValue || r.GROSS<0 || (!r.IsLegacy && Math.Abs(r.NET.Value-(r.GROSS.Value-r.INSURANCE-r.UNION_FEE-r.ADVANCE-r.TAX-r.OTHER+r.REFUND))>1)).ToList();
            if(invalidTotals.Count > 0) {
                review.BlockerCodes.Add("INVALID_TOTALS");
                string ids = FormatEmployeeIdPreview(invalidTotals);
                review.BlockerDetails.Add(BuildBlockerDetail(
                    "INVALID_TOTALS",
                    invalidTotals,
                    DescribeInvalidTotals,
                    $"{invalidTotals.Count} phiếu {ids} thiếu số tiền hoặc không khớp công thức Thực lĩnh.",
                    $"{invalidTotals.Count} NV {ids} có phiếu thiếu số tiền hoặc lệch công thức Thực lĩnh = Tổng thu nhập − Khấu trừ. Mở Chi tiết lương để đối chiếu và tính lại."));
            }

            var unsupported = pending.Where(r => r.IsLegacy && (r.LEGACY!=1 || r.STATUS!="LEGACY_READONLY")).ToList();
            if(unsupported.Count > 0) {
                review.BlockerCodes.Add("UNSUPPORTED_STATE");
                string ids = FormatEmployeeIdPreview(unsupported);
                review.BlockerDetails.Add(BuildBlockerDetail(
                    "UNSUPPORTED_STATE",
                    unsupported,
                    r => $"Trạng thái '{r.STATUS}' không khớp cờ lịch sử (IS_LEGACY={r.LEGACY:0}).",
                    $"{unsupported.Count} phiếu {ids} có trạng thái không hợp lệ để công bố.",
                    $"{unsupported.Count} NV {ids} đang ở trạng thái phiếu không hợp lệ. Kiểm tra và đối chiếu lại tại Bảng lương."));
            }

            // SKIPPED_EMPLOYEES cần đọc DB (NV có hợp đồng nhưng chưa có phiếu): thêm ở ReadReview qua AddSkippedEmployeesBlocker.

            review.CanPublish=permission && pending.Count>0 && review.BlockerCodes.Count==0;
            review.CanRevoke=false;
            using(var hash=SHA256.Create())review.Stamp=Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(new {period,locked,rows}))));
            return review;
        }
        /// <summary>
        /// Chặn công bố khi còn NV có hợp đồng trong kỳ nhưng chưa có phiếu và chưa được đánh dấu "Không trả lương kỳ này":
        /// công bố khóa vĩnh viễn kỳ nên những người này sẽ không bao giờ được tính bổ sung.
        /// </summary>
        public static void AddSkippedEmployeesBlocker(PayrollPublicationReview review, IList<PayrollPendingEmployee> pending)
        {
            if (review == null || pending == null || pending.Count == 0) return;
            string periodText = $"{review.Period % 100:00}/{review.Period / 100}";
            string ids = string.Join(", ", pending.Take(5).Select(p => p.Manv.ToString("0"))) + (pending.Count > 5 ? ", …" : "");
            review.CanPublish = false;
            review.BlockerCodes.Add(PayrollPublicationBlockerCodes.SkippedEmployees);
            review.BlockerDetails.Add(new PayrollPublicationBlockerDetail
            {
                Code = PayrollPublicationBlockerCodes.SkippedEmployees,
                AffectedCount = pending.Count,
                Summary = $"{pending.Count} nhân viên (NV {ids}) có hợp đồng trong kỳ {periodText} nhưng chưa có phiếu lương.",
                Guidance = $"Công bố sẽ khóa vĩnh viễn kỳ {periodText} nên {pending.Count} nhân viên này sẽ không được tính bổ sung nữa. Xử lý dữ liệu rồi Tính bổ sung trên Bảng lương (PC), hoặc đánh dấu \"Không trả lương kỳ này\" kèm lý do.",
                Employees = pending.Take(20).Select(p => new PayrollPublicationBlockerItem
                {
                    Manv = p.Manv,
                    HoTen = p.HoTen,
                    Reason = p.LastIssues.Count == 0 ? "Chưa được tính trong kỳ." : string.Join("; ", p.LastIssues.Select(i => i.Detail).Distinct().Take(3))
                }).ToList()
            });
        }
        private static PayrollPublicationReview ReadReview(OracleConnection conn,OracleTransaction tx,int period,Actor actor)
        {
            var locked=Scalar(conn,tx,"SELECT NVL(KHOA,0) FROM TB_KYCONG WHERE MAKYCONG=:p0",period);
            if(locked==null)throw new InvalidOperationException("Kỳ công chưa được tạo.");
            var rows = ReadRows(conn,tx,period,actor);
            var review=BuildReview(period,Convert.ToInt32(locked)==1,actor.Edit,rows);
            AddSkippedEmployeesBlocker(review,PayrollRunIssueService.QueryPending(conn,tx,period,actor.Company));
            review.Frozen=Convert.ToInt32(Scalar(conn,tx,"SELECT LUONG_CONGBO_LOCKED FROM TB_KYCONG WHERE MAKYCONG=:p0",period))==1;
            if(review.Frozen && review.Pending>0) {
                review.CanPublish=false;
                review.BlockerCodes.Add("PAYROLL_FROZEN");
                var pendingRows = rows.Where(r => !r.IsPublished).ToList();
                review.BlockerDetails.Add(BuildBlockerDetail(
                    "PAYROLL_FROZEN",
                    pendingRows,
                    r => "Kỳ lương đã khóa bất biến sau công bố.",
                    $"Kỳ {period % 100:00}/{period / 100} đã khóa bất biến nhưng còn {pendingRows.Count} phiếu chưa công bố.",
                    ErrorHelper.PayrollFrozenMessage));
            }
            // The attendance period and its revisions are shared across companies.
            int globalCount = actor.Company.HasValue ? Convert.ToInt32(Scalar(conn,tx,"SELECT COUNT(*) FROM TB_BANGLUONG WHERE MAKYCONG=:p0",period)) : review.Total;
            if(actor.Company.HasValue && globalCount != review.Total) {
                review.CanPublish=false;
                review.BlockerCodes.Add("GLOBAL_PERIOD_SCOPE");
                review.BlockerDetails.Add(new PayrollPublicationBlockerDetail {
                    Code="GLOBAL_PERIOD_SCOPE",
                    AffectedCount=Math.Max(0, globalCount - review.Total),
                    Summary=$"Phạm vi tài khoản chỉ thấy {review.Total}/{globalCount} phiếu lương của kỳ {period % 100:00}/{period / 100}.",
                    Guidance=$"Kỳ công {period % 100:00}/{period / 100} có tổng {globalCount} phiếu dùng chung giữa nhiều công ty (tài khoản hiện tại chỉ thấy {review.Total} phiếu). Cần quản trị viên có phạm vi toàn kỳ để công bố."
                });
            }
            review.Stamp=review.Stamp+":"+(review.Frozen?"1":"0");
            return review;
        }
        private static PayrollPublicationChange Apply(OracleConnection conn,OracleTransaction tx,int period,Actor actor,PayrollPublicationCommand command,bool revoke)
        {
            if(revoke)throw new BusinessException("PAYROLL_FROZEN",ErrorHelper.PayrollFrozenMessage);
            Scalar(conn,tx,"SELECT MAKYCONG FROM TB_KYCONG WHERE MAKYCONG=:p0 FOR UPDATE",period);
            using(var lockRows=new OracleCommand("SELECT IDBL FROM TB_BANGLUONG WHERE MAKYCONG=:p0 FOR UPDATE",conn)){
                lockRows.Transaction=tx;lockRows.Parameters.Add("p0",period);using(var reader=lockRows.ExecuteReader())while(reader.Read()){}
            }
            var review=ReadReview(conn,tx,period,actor);
            if(!revoke && review.Total>0 && review.Pending==0)return new PayrollPublicationChange{Period=period,Changed=0};
            if(review.Stamp!=command.ExpectedStamp)throw new InvalidOperationException("Dữ liệu đã thay đổi. Kiểm tra lại trước khi công bố.");
            if(revoke ? !review.CanRevoke : !review.CanPublish)throw new InvalidOperationException("Chưa đủ điều kiện thực hiện. Kiểm tra hướng dẫn trong Công bố lương.");
            if(!revoke && review.LegacyPending>0 && !command.ConfirmLegacy)throw new InvalidOperationException("Cần xác nhận đã đối chiếu hồ sơ lương lịch sử.");
            var rows=ReadRows(conn,tx,period,actor).Where(r=>!r.IsPublished).ToList();
            using(var cmd=new OracleCommand(@"UPDATE TB_BANGLUONG b SET TRANG_THAI='PUBLISHED'
                WHERE b.MAKYCONG=:p0 AND EXISTS(SELECT 1 FROM TB_NHANVIEN n WHERE n.MANV=b.MANV AND (:p1 IS NULL OR n.IDCTY=:p1))",conn)) {
                cmd.Transaction=tx;cmd.BindByName=true;cmd.Parameters.Add("p0",period);cmd.Parameters.Add("p1",actor.Company.HasValue?(object)actor.Company.Value:DBNull.Value);
                if(cmd.ExecuteNonQuery()!=rows.Count)throw new InvalidOperationException("Phiếu lương đã thay đổi. Tải lại dữ liệu.");
            }
            foreach(var row in rows){
                string next="PUBLISHED",action="CONG_BO_BANGLUONG";
                using(var audit=new OracleCommand(@"INSERT INTO TB_SYS_LOG
                    (MANV_THUCHIEN,TEN_THUCHIEN,HANHDONG,TEN_BANG,ID_BAN_GHI,DU_LIEU_MOI,THOIGIAN,MODULE_NAME,TEN_MAY_TINH)
                    VALUES (:p_actor,:p_name,:p_action,'TB_BANGLUONG',:p_id,:p_data,SYSTIMESTAMP,'PAYROLL_PUBLICATION',:p_channel)",conn)){
                    audit.Transaction=tx;audit.BindByName=true;audit.Parameters.Add("p_actor",actor.Id);audit.Parameters.Add("p_name",actor.Name);
                    audit.Parameters.Add("p_action",action);audit.Parameters.Add("p_id",row.IDBL.ToString());
                    audit.Parameters.Add("p_data",JsonConvert.SerializeObject(new {period,oldStatus=row.STATUS,newStatus=next,reason=command.Reason.Trim(),channel=actor.Channel,legacyAcknowledged=command.ConfirmLegacy}));
                    audit.Parameters.Add("p_channel",actor.Channel);audit.ExecuteNonQuery();
                }
                NotificationService.CreateNotification(conn,tx,"Phiếu lương đã được công bố",
                    $"Phiếu lương kỳ {period} đã được công bố. Mở Bảng lương để xem chi tiết. Công bố không đồng nghĩa đã chi trả.",
                    "PAYROLL",actor.Name,"PERSONAL",(long)row.MANV,null,null,"PAYROLL_PUBLISHED",row.IDBL,null);
            }
            return new PayrollPublicationChange{Period=period,Changed=rows.Count};
        }
    }
}
