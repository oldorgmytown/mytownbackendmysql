namespace mytown.Models.DTO_s
{
    public class TransporterContactDto
    {
        public int TransporterRegId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;

        public bool IsLocalLeg { get; set; }
    }
}
