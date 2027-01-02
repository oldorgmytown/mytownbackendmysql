namespace mytown.Models
{
    public class TownListingItemDto
    {
        public int BusRegId { get; set; }
        public string? BusinessName { get; set; }
        public List<string> Types { get; set; } = new();
        public List<string> Categories { get; set; } = new();
        public List<string> SubCategories { get; set; } = new();
        public string? Description { get; set; }
        public string? Logo { get; set; }
        public string? Banner { get; set; }
        public string? Location { get; set; }
        public string? Area { get; set; }
        public string? PostalCode { get; set; }
        public decimal AverageRating { get; set; }
        public int ReviewCount { get; set; }
        public int ConnectionCount { get; set; }
    }

    public class TownListingDto
    {
        public List<TownListingItemDto> Items { get; set; } = new();
        public List<string> Categories { get; set; } = new();
        public List<string> SubCategories { get; set; } = new();
        public List<string> Areas { get; set; } = new();
        public int StoreCount { get; set; }
        public int ServiceCount { get; set; }
        public int TotalCount { get; set; }
    }
}
