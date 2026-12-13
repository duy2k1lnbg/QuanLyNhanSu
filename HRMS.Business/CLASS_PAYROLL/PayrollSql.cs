namespace Bu.CLASS_PAYROLL
{
    /// <summary>
    /// Câu SQL dùng chung cho engine, kiểm tra trước và danh sách "nhân viên chưa tính",
    /// để cả ba cùng một định nghĩa "nhân viên thuộc kỳ lương". Tham số: :p_start, :p_end
    /// (chạy qua <see cref="PayrollPreparationSql.Query{T}"/> để gắn lại tham số theo vị trí).
    /// </summary>
    internal static class PayrollSql
    {
        /// <summary>
        /// Nhân viên có hợp đồng hiệu lực giao với kỳ; mỗi NV một dòng theo hợp đồng mới nhất.
        /// Mức lương ưu tiên TB_LUONG_HIEULUC (bản mới nhất giao với kỳ), sau đó lương thỏa thuận của hợp đồng.
        /// Cột: MANV, HOTEN, BASE_SALARY, IDPB, IDCV, CONTRACT_COUNT, CONTRACT_START, CONTRACT_END.
        /// </summary>
        internal const string EligibleEmployees = @"
                    SELECT MANV, HOTEN, BASE_SALARY, IDPB, IDCV, CONTRACT_COUNT, CONTRACT_START, CONTRACT_END FROM (
                        SELECT nv.MANV, nv.HOTEN,
                               NVL(lh.LUONG_THANG, hd.LUONG_THOA_THUAN) AS BASE_SALARY,
                               nv.IDPB, nv.IDCV, hd.NGAYBATDAU AS CONTRACT_START, hd.NGAYKETTHUC AS CONTRACT_END,
                               COUNT(*) OVER(PARTITION BY nv.MANV) AS CONTRACT_COUNT,
                               ROW_NUMBER() OVER(PARTITION BY nv.MANV ORDER BY hd.NGAYBATDAU DESC, hd.SOHD DESC) AS RN
                        FROM TB_NHANVIEN nv
                        JOIN TB_HOPDONG hd ON hd.MANV = nv.MANV
                        LEFT JOIN (
                            SELECT MANV, LUONG_THANG,
                                   ROW_NUMBER() OVER(PARTITION BY MANV ORDER BY TU_NGAY DESC, ID DESC) AS RN_LH
                            FROM TB_LUONG_HIEULUC
                            WHERE TU_NGAY <= :p_end AND (DEN_NGAY IS NULL OR DEN_NGAY >= :p_start)
                        ) lh ON lh.MANV = nv.MANV AND lh.RN_LH = 1
                        WHERE (nv.DELETED_DATE IS NULL OR nv.DELETED_DATE >= :p_start)
                          AND hd.DEL_DATE IS NULL
                          AND hd.NGAYBATDAU <= :p_end
                          AND (hd.NGAYKETTHUC IS NULL OR hd.NGAYKETTHUC >= :p_start)
                    ) WHERE RN = 1 ORDER BY MANV";
    }
}
