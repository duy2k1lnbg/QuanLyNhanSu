using System.ComponentModel.DataAnnotations.Schema;

namespace DA
{
    public partial class TB_CONGTY
    {
        /// <summary>
        /// Vùng lương tối thiểu theo công ty (1..4). Đọc/ghi qua SQL có tham số trong <c>Bu.CONGTY</c>
        /// để an toàn trước và sau khi chạy migration V1_49__company_wage_region.sql.
        /// </summary>
        [NotMapped]
        public int? VUNG_LUONG { get; set; }
    }
}

