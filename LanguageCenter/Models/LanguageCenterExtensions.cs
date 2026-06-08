// =================================================================
// FILE: Models/LanguageCenterExtensions.cs
//
// HƯỚNG DẪN:
// Bước 1: Chạy SQL/Migration_AddMissingColumns.sql trong SSMS
// Bước 2: Bỏ comment toàn bộ code bên dưới
// Bước 3: Rebuild Solution
//
// Hiện tại comment lại để project build được trước.
// =================================================================

/*
using System;
using System.Data.Linq.Mapping;

namespace LanguageCenter.Models
{
    public partial class UserAccount
    {
        [Column(Name = "FailedLoginCount", DbType = "INT NOT NULL DEFAULT 0")]
        public int FailedLoginCount { get; set; }

        [Column(Name = "LockoutEnd", DbType = "DATETIME NULL", CanBeNull = true)]
        public DateTime? LockoutEnd { get; set; }

        [Column(Name = "ResetToken", DbType = "NVARCHAR(200) NULL", CanBeNull = true)]
        public string ResetToken { get; set; }

        [Column(Name = "ResetTokenExpiry", DbType = "DATETIME NULL", CanBeNull = true)]
        public DateTime? ResetTokenExpiry { get; set; }
    }

    public partial class Consultation
    {
        [Column(Name = "Rating", DbType = "INT NULL", CanBeNull = true)]
        public int? Rating { get; set; }
    }

    public partial class Registration
    {
        [Column(Name = "AttendanceStatus", DbType = "NVARCHAR(50) NULL", CanBeNull = true)]
        public string AttendanceStatus { get; set; }
    }
}
*/
