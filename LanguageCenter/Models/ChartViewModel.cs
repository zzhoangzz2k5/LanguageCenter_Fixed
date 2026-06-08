namespace LanguageCenter.Models
{
    public class MonthlyRevenueItem
    {
        public int Year { get; set; }
        public int Month { get; set; }
        public decimal Total { get; set; }
    }

    public class MonthlyCountItem
    {
        public int Year { get; set; }
        public int Month { get; set; }
        public int Count { get; set; }
    }

    public class TopClassItem
    {
        public string ClassName { get; set; }
        public int StudentCount { get; set; }
    }
}
