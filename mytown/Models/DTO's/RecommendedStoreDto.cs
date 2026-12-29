namespace mytown.Models.DTO_s
{
    public class RecommendedStoreDto
    {
        public int BusRegId { get; set; }
        public string StoreName { get; set; }
        public string? Tagline { get; set; }
        public int BusServId { get; set; }
        public string? CategoryName { get; set; }
        public string? StoreLogo { get; set; }
        public string? StoreBanner { get; set; }
        public string? Town { get; set; }
        public string? City { get; set; }
        public string? State { get; set; }
        public string? Country { get; set; }
        public int ConnectionCount { get; set; }
        public decimal Rating { get; set; }
        public int ReviewCount { get; set; }
        public int MyOrderCount { get; set; }
    }
}