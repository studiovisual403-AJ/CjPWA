CREATE TABLE `order_returns` (
    `return_id` int NOT NULL AUTO_INCREMENT,
    `order_id` int NOT NULL,
    `customer_id` int NOT NULL,
    `reason` varchar(100) NOT NULL,
    `status` varchar(20) NOT NULL DEFAULT 'Requested',
    `resolution` varchar(20) NULL,
    `admin_response` varchar(100) NULL,
    `requested_at` datetime NOT NULL,
    `updated_at` datetime NOT NULL,
    PRIMARY KEY (`return_id`),
    UNIQUE KEY `IX_order_returns_order_id` (`order_id`),
    CONSTRAINT `FK_order_returns_orders_order_id`
        FOREIGN KEY (`order_id`) REFERENCES `orders` (`order_id`)
        ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
