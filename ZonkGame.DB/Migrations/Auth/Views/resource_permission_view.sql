CREATE OR REPLACE VIEW resource_permission_view AS
SELECT DISTINCT
    ar.id AS api_resource_id,
    ar.api_name,
    ar.route,
    ar.http_method,
    p.id AS permission_id,
    p.name AS permission_name,
    r.id AS role_id,
    r."Name" AS role_name,
    arp.id IS NOT NULL AS is_checked
FROM api_resource ar
CROSS JOIN permission p
LEFT JOIN api_resource_permission arp ON arp.permission_id = p.id AND arp.api_resource_id = ar.id
LEFT JOIN role_permission rp ON rp.permission_id = p.id
LEFT JOIN role r ON r.id = rp.role_id;
