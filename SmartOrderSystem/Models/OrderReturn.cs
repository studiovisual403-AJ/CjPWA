using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SmartOrderSystem.Models
{
    [Table("order_returns")]
    public class OrderReturn
    {
        [Key]
        [Column("return_id")]
        public int return_id { get; set; }

        [Column("order_id")]
        public int order_id { get; set; }

        [Column("customer_id")]
        public int customer_id { get; set; }

        [Required]
        [MaxLength(100)]
        [Column(TypeName = "varchar(100)")]
        public string reason { get; set; } = string.Empty;

        [Required]
        [MaxLength(20)]
        [Column(TypeName = "varchar(20)")]
        public string status { get; set; } = "Requested";

        [MaxLength(20)]
        [Column(TypeName = "varchar(20)")]
        public string? resolution { get; set; }

        [MaxLength(100)]
        [Column(TypeName = "varchar(100)")]
        public string? admin_response { get; set; }

        [Column("requested_at")]
        public DateTime requested_at { get; set; }

        [Column("updated_at")]
        public DateTime updated_at { get; set; }
    }
}
