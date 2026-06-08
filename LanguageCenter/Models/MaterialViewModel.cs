using System;

namespace LanguageCenter.Models
{
    public class MaterialViewModel
    {
        public string FileName    { get; set; }
        public string DisplayName { get; set; }
        public int    FileSizeKB  { get; set; }
        public DateTime UploadedAt { get; set; }
    }
}
