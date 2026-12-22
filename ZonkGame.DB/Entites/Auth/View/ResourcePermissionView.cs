using System.ComponentModel.DataAnnotations.Schema;

namespace ZonkGame.DB.Entites.Auth.View
{
    /// <summary>
    /// Resolution and access to resource
    /// </summary>
    public class ResourcePermissionView
    {
        /// <summary>ID resource</summary>
        [Column("api_resource_id")]
        public Guid ApiResourceId { get; set; }

        /// <summary>The name of the API</summary>
        [Column("api_name")]
        public string ApiName { get; set; } = null!;

        /// <summary>Controller</summary>
        [Column("route")]
        public string Route { get; set; } = null!;

        /// <summary>Method</summary>
        [Column("http_method")]
        public string HttpMethod { get; set; } = null!;

        /// <summary>ID resolutions</summary>
        [Column("permission_id")]
        public Guid PermissionId { get; set; }

        /// <summary>The name of the resolution</summary>
        [Column("permission_name")]
        public string PermissionName { get; set; } = null!;

        /// <summary>ID roles</summary>
        [Column("role_id")]
        public Guid? RoleId { get; set; }

        /// <summary>The name of the role</summary>
        [Column("role_name")]
        public string? RoleName { get; set; }

        /// <summary>Does the permit have access</summary>
        [Column("is_checked")]
        public bool IsChecked { get; set; }
    }
}
