using SmartRetail.Domain.Common;

namespace SmartRetail.Domain.Entities
{
    public enum DeviceType
    {
        CountingSensor = 0,
        SmartCamera = 1,
        RaspberryPi = 2,
        ESP = 3
    }

    public class Device : BaseEntity
    {
        public string DeviceCode { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public DeviceType Type { get; set; }
        public bool IsOnline { get; set; } = false;
        public DateTime? LastPing { get; set; }

        public int StoreId { get; set; }
        public Store Store { get; set; } = null!;
    }
}
