namespace ServiceCatalog.Cli;

/// <summary>A sample facet: written to configs/appspec.&lt;Name&gt;.json by `init`.</summary>
public sealed record TemplateFacet(string Name, string Json);

/// <summary>A diagram type for `init --type`: a set of sample facets that render together.</summary>
public sealed record DiagramTemplate(string Id, string[] Aliases, string Description, TemplateFacet[] Facets);

/// <summary>
/// Sample configs for `service-catalog init`. Every sample passes `check` and renders: it declares its own
/// layers, node types (shapes, colours), and relationship types, so it doubles as a reference for the format.
/// "{{SYSTEM}}" is replaced by the --name value.
/// </summary>
public static class TemplateLibrary
{
    public static readonly DiagramTemplate[] Templates =
    [
        new("c4", ["c4-model"], "C4 model: Context, Container, Component, and Code views, with rules, sources, and versions",
        [
            new("context", Context), new("containers", Containers), new("components", Components), new("code", Code),
            new("rules", Rules), new("sources", Sources), new("versions", Versions),
        ]),
        new("viewpoint", ["viewpoints", "archimate"], "ArchiMate-style viewpoints: Business, Application, and Technology layers",
            [new("business", Business), new("application", Application), new("technology", Technology)]),
        new("design", ["architecture", "architectural-design"], "Architectural design: layered architecture and ports & adapters (hexagonal)",
            [new("layers", Layers), new("hexagonal", Hexagonal)]),
        new("deployment", ["infrastructure"], "Deployment: users, edge, cluster workloads, and managed data services",
            [new("deployment", Deployment)]),
        new("dataflow", ["dfd", "data-flow"], "Data flow diagram: external entities, processes, and data stores",
            [new("dataflow", DataFlow)]),
        new("events", ["event-driven", "eda"], "Event-driven flows: producers, topics, and consumers",
            [new("events", Events)]),
        new("swimlane", ["swimlanes", "process", "bpmn-lanes"], "Swimlane / process: one column per actor or service, steps and hand-offs between them",
            [new("swimlane", Swimlane)]),
        new("paths", ["entry-paths", "traces"], "Entry paths: REST, gRPC, and consumer entries, five most referenced per type, then a container or context choice",
            [new("paths", Paths), new("paths-rest", PathsRest)]),
    ];

    public static DiagramTemplate? Find(string id) =>
        Templates.FirstOrDefault(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase) || t.Aliases.Contains(id, StringComparer.OrdinalIgnoreCase));

    /// <summary>A facet of any template by name, for --include (e.g. --include deployment).</summary>
    public static TemplateFacet? FindFacet(string name) =>
        Templates.SelectMany(t => t.Facets).FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>A small custom view for --include names no template knows.</summary>
    public static TemplateFacet Generic(string name, string label) => new(name, """
        {
          "label": "{{LABEL}}",
          "title": "{{LABEL}}",
          "order": 100,
          "layers": [
            { "id": "sources", "title": "Sources", "style": "client" },
            { "id": "core", "title": "Core", "style": "core" },
            { "id": "targets", "title": "Targets" }
          ],
          "nodeTypes": {
            "element": { "label": "Element", "shape": "rounded", "fill": "#eef4ff", "stroke": "#1f4b73" },
            "data-store": { "label": "Data store", "shape": "cylinder", "fill": "#eef6ff", "stroke": "#2563eb" }
          },
          "relationshipTypes": {
            "calls": { "label": "Calls", "short": "Calls", "color": "#1f4b73", "line": "solid" },
            "reads": { "label": "Reads from", "short": "Reads", "color": "#2563eb", "line": "dotted" }
          },
          "nodes": [
            { "id": "first", "name": "First element", "layer": "sources", "kind": "element", "description": "Replace with your own element." },
            { "id": "second", "name": "Second element", "layer": "core", "kind": "element", "description": "Replace with your own element." },
            { "id": "third", "name": "Third element", "layer": "targets", "kind": "data-store", "description": "Replace with your own element." }
          ],
          "relationships": [
            { "id": "first-calls-second", "from": "first", "to": "second", "via": "calls", "channel": "API", "condition": "Example relationship" },
            { "id": "second-reads-third", "from": "second", "to": "third", "via": "reads", "channel": "Query", "condition": "Example relationship" }
          ]
        }
        """.Replace("{{LABEL}}", label));

    // ------------------------------------------------------------------ C4

    private const string Context = """
        {
          "title": "{{SYSTEM}} Catalog",
          "system": { "id": "system", "name": "{{SYSTEM}}", "description": "{{SYSTEM}}. Its containers appear as one software system at Context level." },
          "sections": { "actors": "People", "system": "System under consideration", "external": "External systems" },
          "actorLayers": ["client"],
          "externalLayers": ["external"],
          "displayNames": {}
        }
        """;

    private const string Containers = """
        {
          "layers": [
            { "id": "client", "title": "People", "style": "client" },
            { "id": "edge", "title": "Entry" },
            { "id": "core", "title": "Core services", "style": "core" },
            { "id": "infra", "title": "Infrastructure and storage" },
            { "id": "external", "title": "External systems" }
          ],
          "nodeTypes": {
            "person": { "label": "Person", "shape": "person", "fill": "#eef4ff", "stroke": "#1f4b73" },
            "service": { "label": "Service", "shape": "box" },
            "database": { "label": "Database", "shape": "cylinder", "fill": "#eef6ff", "stroke": "#2563eb" },
            "cache": { "label": "Cache", "shape": "cylinder", "fill": "#fef2f2", "stroke": "#dc2626" },
            "broker": { "label": "Message broker", "shape": "hexagon", "fill": "#fff7ed", "stroke": "#f97316" },
            "external-system": { "label": "External system", "shape": "rounded", "fill": "#f6f7f8", "stroke": "#6b7280" }
          },
          "relationshipTypes": {
            "http": { "label": "HTTP or gRPC", "short": "HTTP", "color": "#059669", "line": "dotted" },
            "kafka": { "label": "Kafka / Event", "short": "Kafka", "color": "#f97316", "line": "dashed" },
            "sql": { "label": "SQL / Database", "short": "SQL", "color": "#2563eb", "line": "dotted" },
            "redis": { "label": "Redis / Cache", "short": "Redis", "color": "#dc2626", "line": "dotted" }
          },
          "nodes": [
            { "id": "customer", "name": "Customer", "layer": "client", "kind": "person", "status": "present", "description": "Places and tracks orders." },
            {
              "id": "gateway", "name": "API Gateway", "layer": "edge", "kind": "service", "status": "present", "description": "Routes public requests to the core services.",
              "environments": [
                { "id": "local", "name": "Local", "http": "HTTP_ADDRESS_TODO", "grpc": "GRPC_ADDRESS_TODO", "access": "ACCESS_NOTE_TODO" },
                { "id": "production", "name": "Production", "http": "HTTP_ADDRESS_TODO", "grpc": "GRPC_ADDRESS_TODO", "access": "ACCESS_NOTE_TODO" }
              ]
            },
            {
              "id": "orders", "name": "Orders", "layer": "core", "kind": "service", "status": "present", "description": "Creates orders and takes payments.",
              "environments": [
                { "id": "local", "name": "Local", "http": "HTTP_ADDRESS_TODO", "grpc": "GRPC_ADDRESS_TODO", "access": "ACCESS_NOTE_TODO" },
                { "id": "production", "name": "Production", "http": "HTTP_ADDRESS_TODO", "grpc": "GRPC_ADDRESS_TODO", "access": "ACCESS_NOTE_TODO" }
              ]
            },
            {
              "id": "notifications", "name": "Notifications", "layer": "core", "kind": "service", "status": "present", "description": "Sends order confirmations.",
              "environments": [
                { "id": "local", "name": "Local", "http": "HTTP_ADDRESS_TODO", "grpc": "GRPC_ADDRESS_TODO", "access": "ACCESS_NOTE_TODO" },
                { "id": "production", "name": "Production", "http": "HTTP_ADDRESS_TODO", "grpc": "GRPC_ADDRESS_TODO", "access": "ACCESS_NOTE_TODO" }
              ]
            },
            { "id": "kafka", "name": "Kafka", "layer": "infra", "kind": "broker", "status": "present", "description": "Event broker." },
            { "id": "redis", "name": "Redis", "layer": "infra", "kind": "cache", "status": "present", "description": "Shared cache." },
            { "id": "sql.orders", "name": "Orders database", "layer": "infra", "kind": "database", "status": "present", "description": "Orders and payments." },
            { "id": "payment-provider", "name": "Payment provider", "layer": "external", "kind": "external-system", "status": "present", "description": "Third-party card payments." },
            { "id": "email-provider", "name": "Email provider", "layer": "external", "kind": "external-system", "status": "present", "description": "Transactional email service." }
          ],
          "relationships": [
            { "id": "http-customer-gateway", "from": "customer", "to": "gateway", "via": "http", "role": "calls", "channel": "HTTPS /api", "condition": "Customer places and tracks orders", "dataModel": "REST JSON", "delivery": "sync" },
            { "id": "http-gateway-orders", "from": "gateway", "to": "orders", "via": "http", "role": "calls", "channel": "/orders", "condition": "Routes order requests", "dataModel": "CreateOrder / GetOrder", "delivery": "sync" },
            { "id": "sql-orders", "from": "orders", "to": "sql.orders", "via": "sql", "role": "read-write", "channel": "OrdersDbContext", "condition": "Stores orders", "dataModel": "Order", "delivery": "sync" },
            {
              "id": "redis-orders", "from": "orders", "to": "redis", "via": "redis", "role": "read-write", "channel": "orders:{id}", "condition": "Caches order summaries", "dataModel": "OrderSummary", "delivery": "sync",
              "details": { "keys": "orders:{id}", "cachedValue": "OrderSummary", "reason": "Fast order lookups" }
            },
            { "id": "kafka-order-created", "from": "orders", "to": "notifications", "via": "kafka", "role": "producer", "channel": "shop.orders.order-created", "condition": "An order was placed", "dataModel": "OrderCreated", "delivery": "async" },
            { "id": "http-orders-payment", "from": "orders", "to": "payment-provider", "via": "http", "role": "calls", "channel": "PaymentClient", "condition": "Charges the customer", "dataModel": "ChargeRequest / ChargeResult", "delivery": "sync" },
            { "id": "http-notifications-email", "from": "notifications", "to": "email-provider", "via": "http", "role": "calls", "channel": "EmailClient", "condition": "Sends the order confirmation", "dataModel": "EmailMessage", "delivery": "sync" }
          ]
        }
        """;

    private const string Components = """
        {
          "containers": {
            "gateway": {
              "components": [
                { "id": "gateway.proxy", "name": "Reverse Proxy", "description": "Forwards requests to the core services.", "classes": [{ "name": "RouteForwarder", "methods": ["Forward"] }] }
              ]
            },
            "orders": {
              "components": [
                { "id": "orders.api", "name": "Orders API", "description": "HTTP endpoints.", "classes": [{ "name": "OrdersController", "methods": ["Create", "Get"] }] },
                { "id": "orders.application", "name": "Application", "description": "Use cases.", "classes": [{ "name": "CreateOrderHandler", "methods": ["Handle"] }] },
                { "id": "orders.persistence", "name": "Persistence", "description": "Database access.", "classes": [{ "name": "OrderRepository", "methods": ["Add", "Find"] }] },
                { "id": "orders.cache", "name": "Cache", "description": "Order summary cache.", "classes": [{ "name": "OrderCache", "methods": ["Get", "Set"] }] },
                { "id": "orders.kafka", "name": "Kafka Publisher", "description": "Publishes order events.", "classes": [{ "name": "OrderEventsPublisher", "methods": ["Publish"] }] },
                { "id": "orders.client", "name": "Payment Client", "description": "Calls the payment provider.", "classes": [{ "name": "PaymentClient", "methods": ["Charge"] }] }
              ]
            },
            "notifications": {
              "components": [
                { "id": "notifications.kafka", "name": "Kafka Consumer", "description": "Receives order events.", "classes": [{ "name": "OrderCreatedConsumer", "methods": ["Handle"] }] },
                { "id": "notifications.application", "name": "Application", "description": "Builds confirmations.", "classes": [{ "name": "SendConfirmationHandler", "methods": ["Handle"] }] },
                { "id": "notifications.client", "name": "Email Client", "description": "Calls the email provider.", "classes": [{ "name": "EmailClient", "methods": ["Send"] }] }
              ]
            }
          }
        }
        """;

    private const string Code = """
        {
          "redis": [
            {
              "id": "orders-summary-cache", "containerId": "orders", "title": "Order summary cache", "channel": "orders:{id}",
              "writers": [{ "name": "OrderCache", "methods": ["Set"] }],
              "readers": [{ "name": "OrderQueryHandler", "methods": ["Handle"] }]
            }
          ],
          "sides": {
            "gateway": {
              "http": { "callers": [{ "name": "RouteForwarder", "methods": ["Forward"] }], "handlers": [], "acl": [] }
            },
            "orders": {
              "sql": { "writers": [{ "name": "OrderRepository", "methods": ["Add"] }], "readers": [{ "name": "OrderRepository", "methods": ["Find"] }] },
              "http": {
                "callers": [{ "name": "CreateOrderHandler", "methods": ["Handle"] }],
                "handlers": [{ "name": "OrdersController", "methods": ["Create", "Get"] }],
                "acl": [{ "name": "PaymentClient", "methods": ["Charge"] }]
              },
              "kafka": { "writers": [{ "name": "OrderEventsPublisher", "methods": ["Publish"] }], "readers": [] }
            },
            "notifications": {
              "kafka": { "writers": [], "readers": [{ "name": "OrderCreatedConsumer", "methods": ["Handle"] }] },
              "http": { "callers": [{ "name": "SendConfirmationHandler", "methods": ["Handle"] }], "handlers": [], "acl": [{ "name": "EmailClient", "methods": ["Send"] }] }
            }
          },
          "kafka": [],
          "sql": [],
          "http": []
        }
        """;

    private const string Rules = """
        {
          "requiredNodes": ["gateway", "orders"],
          "requiredRelationshipFields": ["id", "source", "target", "type", "label", "condition"],
          "nodesWithoutEdges": [],
          "allowIsolated": ["kafka"],
          "requiredEnvironments": { "service": ["local", "production"] },
          "placeholderKinds": ["person", "external-client"],
          "requiredDetails": { "redis": ["keys", "cachedValue", "reason"] },
          "requireTemplatesFor": [],
          "brokers": { "kafka": "kafka" }
        }
        """;

    private const string Sources = """
        {
          "workspaceRoot": "..",
          "azureDevOpsProject": null,
          "excludeRepositories": [],
          "repositoryIds": {},
          "repositoryPrefixes": {},
          "excludeDirectories": [],
          "serviceHints": {},
          "templateAliases": {},
          "cacheTypes": {}
        }
        """;

    private const string Versions = """
        { "version": "0.1.0", "serviceHostVersions": {} }
        """;

    // ------------------------------------------------------------------ Viewpoints (ArchiMate-style)

    private const string Business = """
        {
          "label": "Business",
          "title": "Business layer viewpoint",
          "order": 50,
          "layers": [
            { "id": "actors", "title": "Business actors and roles", "style": "client" },
            { "id": "processes", "title": "Business processes and events", "style": "core" },
            { "id": "services", "title": "Business services" }
          ],
          "nodeTypes": {
            "business-actor": { "label": "Business actor", "shape": "person", "fill": "#fff2b3", "stroke": "#b38f00" },
            "business-role": { "label": "Business role", "shape": "rounded", "fill": "#fff2b3", "stroke": "#b38f00" },
            "business-process": { "label": "Business process", "shape": "rounded", "fill": "#fff8d6", "stroke": "#b38f00" },
            "business-event": { "label": "Business event", "shape": "ellipse", "fill": "#fff8d6", "stroke": "#b38f00" },
            "business-service": { "label": "Business service", "shape": "ellipse", "fill": "#fff2b3", "stroke": "#b38f00" }
          },
          "relationshipTypes": {
            "assignment": { "label": "Assignment", "short": "Assigned", "color": "#b38f00", "line": "solid" },
            "triggering": { "label": "Triggering", "short": "Triggers", "color": "#6b7280", "line": "dashed" },
            "realization": { "label": "Realization", "short": "Realizes", "color": "#2563eb", "line": "dashed" },
            "serving": { "label": "Serving", "short": "Serves", "color": "#059669", "line": "dotted" }
          },
          "nodes": [
            { "id": "customer-actor", "name": "Customer", "layer": "actors", "kind": "business-actor", "description": "Buys products." },
            { "id": "sales-clerk", "name": "Sales clerk", "layer": "actors", "kind": "business-role", "description": "Handles incoming orders." },
            { "id": "order-received", "name": "Order received", "layer": "processes", "kind": "business-event", "description": "A customer submitted an order." },
            { "id": "handle-order", "name": "Handle order", "layer": "processes", "kind": "business-process", "description": "Checks and accepts the order." },
            { "id": "ship-order", "name": "Ship order", "layer": "processes", "kind": "business-process", "description": "Packs and ships the goods." },
            { "id": "order-service", "name": "Order service", "layer": "services", "kind": "business-service", "description": "Ordering offered to customers." },
            { "id": "payment-service", "name": "Payment service", "layer": "services", "kind": "business-service", "description": "Payment handling used by order handling." }
          ],
          "relationships": [
            { "id": "clerk-handles", "from": "sales-clerk", "to": "handle-order", "via": "assignment", "channel": "Performs", "condition": "The sales clerk performs order handling." },
            { "id": "received-triggers", "from": "order-received", "to": "handle-order", "via": "triggering", "channel": "Starts", "condition": "Every received order starts order handling." },
            { "id": "handle-triggers-ship", "from": "handle-order", "to": "ship-order", "via": "triggering", "channel": "Then", "condition": "Accepted orders are shipped." },
            { "id": "handle-realizes", "from": "handle-order", "to": "order-service", "via": "realization", "channel": "Realizes", "condition": "Order handling realizes the order service." },
            { "id": "service-serves-customer", "from": "order-service", "to": "customer-actor", "via": "serving", "channel": "Serves", "condition": "Customers use the order service." },
            { "id": "payment-serves-handle", "from": "payment-service", "to": "handle-order", "via": "serving", "channel": "Serves", "condition": "Order handling uses payments." }
          ]
        }
        """;

    private const string Application = """
        {
          "label": "Application",
          "title": "Application layer viewpoint",
          "order": 51,
          "layers": [
            { "id": "interfaces", "title": "Application interfaces", "style": "client" },
            { "id": "services", "title": "Application services" },
            { "id": "components", "title": "Application components", "style": "core" },
            { "id": "data", "title": "Data objects" }
          ],
          "nodeTypes": {
            "application-interface": { "label": "Application interface", "shape": "ellipse", "fill": "#d6f5ff", "stroke": "#0077a8" },
            "application-service": { "label": "Application service", "shape": "rounded", "fill": "#e8f9ff", "stroke": "#0077a8" },
            "application-component": { "label": "Application component", "shape": "box", "fill": "#d6f5ff", "stroke": "#0077a8" },
            "data-object": { "label": "Data object", "shape": "cylinder", "fill": "#f0fbff", "stroke": "#0077a8" }
          },
          "relationshipTypes": {
            "serving": { "label": "Serving", "short": "Serves", "color": "#059669", "line": "dotted" },
            "realization": { "label": "Realization", "short": "Realizes", "color": "#2563eb", "line": "dashed" },
            "flow": { "label": "Flow", "short": "Flow", "color": "#f97316", "line": "dashed" },
            "access": { "label": "Access", "short": "Accesses", "color": "#6b7280", "line": "dotted" }
          },
          "nodes": [
            { "id": "web-shop", "name": "Web shop UI", "layer": "interfaces", "kind": "application-interface", "description": "Customer-facing web interface." },
            { "id": "order-api", "name": "Order API", "layer": "interfaces", "kind": "application-interface", "description": "API for partner systems." },
            { "id": "order-management", "name": "Order management", "layer": "services", "kind": "application-service", "description": "Creating and tracking orders." },
            { "id": "payment-processing", "name": "Payment processing", "layer": "services", "kind": "application-service", "description": "Charging and refunding." },
            { "id": "order-app", "name": "Order application", "layer": "components", "kind": "application-component", "description": "Implements order management." },
            { "id": "payment-app", "name": "Payment application", "layer": "components", "kind": "application-component", "description": "Implements payment processing." },
            { "id": "order-data", "name": "Order", "layer": "data", "kind": "data-object", "description": "Order data object." },
            { "id": "invoice-data", "name": "Invoice", "layer": "data", "kind": "data-object", "description": "Invoice data object." }
          ],
          "relationships": [
            { "id": "order-management-serves-web", "from": "order-management", "to": "web-shop", "via": "serving", "channel": "Serves", "condition": "The web shop uses order management." },
            { "id": "order-management-serves-api", "from": "order-management", "to": "order-api", "via": "serving", "channel": "Serves", "condition": "The order API exposes order management." },
            { "id": "order-app-realizes", "from": "order-app", "to": "order-management", "via": "realization", "channel": "Realizes", "condition": "The order application implements the service." },
            { "id": "payment-app-realizes", "from": "payment-app", "to": "payment-processing", "via": "realization", "channel": "Realizes", "condition": "The payment application implements the service." },
            { "id": "order-to-payment", "from": "order-app", "to": "payment-app", "via": "flow", "channel": "Payment request", "condition": "Orders are sent for payment." },
            { "id": "order-app-accesses-order", "from": "order-app", "to": "order-data", "via": "access", "channel": "Reads/writes", "condition": "Stores orders." },
            { "id": "payment-app-accesses-invoice", "from": "payment-app", "to": "invoice-data", "via": "access", "channel": "Writes", "condition": "Creates invoices." }
          ]
        }
        """;

    private const string Technology = """
        {
          "label": "Technology",
          "title": "Technology layer viewpoint",
          "order": 52,
          "layers": [
            { "id": "devices", "title": "Devices", "style": "client" },
            { "id": "networks", "title": "Networks" },
            { "id": "nodes", "title": "Nodes", "style": "core" },
            { "id": "software", "title": "System software" }
          ],
          "nodeTypes": {
            "device": { "label": "Device", "shape": "rounded", "fill": "#dcf5d0", "stroke": "#3d8b2f" },
            "network": { "label": "Communication network", "shape": "hexagon", "fill": "#e9f9e2", "stroke": "#3d8b2f" },
            "node": { "label": "Node", "shape": "box", "fill": "#dcf5d0", "stroke": "#3d8b2f" },
            "system-software": { "label": "System software", "shape": "ellipse", "fill": "#e9f9e2", "stroke": "#3d8b2f" }
          },
          "relationshipTypes": {
            "hosting": { "label": "Assignment", "short": "Hosts", "color": "#3d8b2f", "line": "solid" },
            "association": { "label": "Association", "short": "Connects", "color": "#6b7280", "line": "dotted" },
            "serving": { "label": "Serving", "short": "Serves", "color": "#059669", "line": "dotted" }
          },
          "nodes": [
            { "id": "customer-device", "name": "Customer device", "layer": "devices", "kind": "device", "description": "Browser or mobile phone." },
            { "id": "internet", "name": "Internet", "layer": "networks", "kind": "network", "description": "Public network." },
            { "id": "lan", "name": "Data center LAN", "layer": "networks", "kind": "network", "description": "Private network." },
            { "id": "app-server", "name": "Application server", "layer": "nodes", "kind": "node", "description": "Runs the applications." },
            { "id": "db-server", "name": "Database server", "layer": "nodes", "kind": "node", "description": "Runs the database." },
            { "id": "dotnet-runtime", "name": "ASP.NET Core runtime", "layer": "software", "kind": "system-software", "description": "Application runtime." },
            { "id": "postgres", "name": "PostgreSQL", "layer": "software", "kind": "system-software", "description": "Relational database." }
          ],
          "relationships": [
            { "id": "device-internet", "from": "customer-device", "to": "internet", "via": "association", "channel": "HTTPS", "condition": "Customers connect over the internet." },
            { "id": "internet-app", "from": "internet", "to": "app-server", "via": "association", "channel": "HTTPS 443", "condition": "Public traffic reaches the application server." },
            { "id": "app-lan", "from": "app-server", "to": "lan", "via": "association", "channel": "TCP", "condition": "Application server joins the private network." },
            { "id": "lan-db", "from": "lan", "to": "db-server", "via": "association", "channel": "TCP 5432", "condition": "Database traffic stays private." },
            { "id": "app-hosts-runtime", "from": "app-server", "to": "dotnet-runtime", "via": "hosting", "channel": "Hosts", "condition": "The server runs the runtime." },
            { "id": "db-hosts-postgres", "from": "db-server", "to": "postgres", "via": "hosting", "channel": "Hosts", "condition": "The server runs PostgreSQL." },
            { "id": "postgres-serves-runtime", "from": "postgres", "to": "dotnet-runtime", "via": "serving", "channel": "SQL", "condition": "Applications store data in PostgreSQL." }
          ]
        }
        """;

    // ------------------------------------------------------------------ Architectural design

    private const string Layers = """
        {
          "label": "Layers",
          "title": "Layered architecture",
          "order": 60,
          "layers": [
            { "id": "presentation", "title": "Presentation", "style": "client" },
            { "id": "application", "title": "Application", "style": "core" },
            { "id": "domain", "title": "Domain", "style": "core" },
            { "id": "infrastructure", "title": "Infrastructure" }
          ],
          "nodeTypes": {
            "ui": { "label": "User interface", "shape": "rounded", "fill": "#eef4ff", "stroke": "#1f4b73" },
            "controller": { "label": "Controller", "shape": "box" },
            "use-case": { "label": "Use case", "shape": "ellipse", "fill": "#e8f0f8", "stroke": "#1f4b73" },
            "entity": { "label": "Entity / aggregate", "shape": "box", "fill": "#eef3ee", "stroke": "#3d8b2f" },
            "repository": { "label": "Repository", "shape": "box", "fill": "#fff7ed", "stroke": "#c2410c" },
            "database": { "label": "Database", "shape": "cylinder", "fill": "#eef6ff", "stroke": "#2563eb" }
          },
          "relationshipTypes": {
            "calls": { "label": "Calls", "short": "Calls", "color": "#1f4b73", "line": "solid" },
            "depends": { "label": "Depends on", "short": "Depends", "color": "#6b7280", "line": "dashed" },
            "persists": { "label": "Persists to", "short": "Persists", "color": "#2563eb", "line": "dotted" }
          },
          "nodes": [
            { "id": "web-ui", "name": "Web UI", "layer": "presentation", "kind": "ui", "description": "Pages and forms." },
            { "id": "orders-controller", "name": "OrdersController", "layer": "presentation", "kind": "controller", "description": "HTTP endpoints for orders." },
            { "id": "place-order", "name": "Place order", "layer": "application", "kind": "use-case", "description": "Validates and creates an order." },
            { "id": "cancel-order", "name": "Cancel order", "layer": "application", "kind": "use-case", "description": "Cancels an open order." },
            { "id": "order-aggregate", "name": "Order aggregate", "layer": "domain", "kind": "entity", "description": "Order rules and state." },
            { "id": "customer-entity", "name": "Customer", "layer": "domain", "kind": "entity", "description": "Customer rules." },
            { "id": "order-repository", "name": "OrderRepository", "layer": "infrastructure", "kind": "repository", "description": "Loads and saves orders." },
            { "id": "orders-db", "name": "Orders database", "layer": "infrastructure", "kind": "database", "description": "Relational store." }
          ],
          "relationships": [
            { "id": "ui-controller", "from": "web-ui", "to": "orders-controller", "via": "calls", "channel": "HTTP", "condition": "Form submissions" },
            { "id": "controller-place", "from": "orders-controller", "to": "place-order", "via": "calls", "channel": "Command", "condition": "POST /orders" },
            { "id": "controller-cancel", "from": "orders-controller", "to": "cancel-order", "via": "calls", "channel": "Command", "condition": "DELETE /orders/{id}" },
            { "id": "place-order-order", "from": "place-order", "to": "order-aggregate", "via": "depends", "channel": "Domain model", "condition": "Creates the aggregate" },
            { "id": "place-order-customer", "from": "place-order", "to": "customer-entity", "via": "depends", "channel": "Domain model", "condition": "Checks the customer" },
            { "id": "cancel-order-order", "from": "cancel-order", "to": "order-aggregate", "via": "depends", "channel": "Domain model", "condition": "Changes the order state" },
            { "id": "place-order-repository", "from": "place-order", "to": "order-repository", "via": "calls", "channel": "IOrderRepository", "condition": "Saves the new order" },
            { "id": "repository-db", "from": "order-repository", "to": "orders-db", "via": "persists", "channel": "SQL", "condition": "Order rows" }
          ]
        }
        """;

    private const string Hexagonal = """
        {
          "label": "Hexagonal",
          "title": "Ports and adapters",
          "order": 61,
          "layers": [
            { "id": "driving", "title": "Driving adapters", "style": "client" },
            { "id": "inbound", "title": "Inbound ports" },
            { "id": "domain", "title": "Domain", "style": "core" },
            { "id": "outbound", "title": "Outbound ports" },
            { "id": "driven", "title": "Driven adapters" }
          ],
          "nodeTypes": {
            "adapter": { "label": "Adapter", "shape": "rounded", "fill": "#f6f7f8", "stroke": "#39424e" },
            "port": { "label": "Port", "shape": "hexagon", "fill": "#eef4ff", "stroke": "#1f4b73" },
            "domain": { "label": "Domain", "shape": "hexagon", "fill": "#e8f0f8", "stroke": "#1f4b73" }
          },
          "relationshipTypes": {
            "drives": { "label": "Drives", "short": "Drives", "color": "#1f4b73", "line": "solid" },
            "implements": { "label": "Implements", "short": "Implements", "color": "#6b7280", "line": "dashed" },
            "uses": { "label": "Uses", "short": "Uses", "color": "#059669", "line": "dotted" }
          },
          "nodes": [
            { "id": "rest-adapter", "name": "REST API", "layer": "driving", "kind": "adapter", "description": "HTTP controllers." },
            { "id": "cli-adapter", "name": "CLI", "layer": "driving", "kind": "adapter", "description": "Command-line tool." },
            { "id": "place-order-port", "name": "PlaceOrder", "layer": "inbound", "kind": "port", "description": "Use-case interface." },
            { "id": "query-orders-port", "name": "QueryOrders", "layer": "inbound", "kind": "port", "description": "Query interface." },
            { "id": "order-domain", "name": "Order domain", "layer": "domain", "kind": "domain", "description": "Business rules, no framework code." },
            { "id": "payment-port", "name": "PaymentGateway", "layer": "outbound", "kind": "port", "description": "Payment interface needed by the domain." },
            { "id": "persistence-port", "name": "OrderStore", "layer": "outbound", "kind": "port", "description": "Storage interface needed by the domain." },
            { "id": "payment-adapter", "name": "Payment provider client", "layer": "driven", "kind": "adapter", "description": "Implements PaymentGateway." },
            { "id": "sql-adapter", "name": "SQL order store", "layer": "driven", "kind": "adapter", "description": "Implements OrderStore." }
          ],
          "relationships": [
            { "id": "rest-place", "from": "rest-adapter", "to": "place-order-port", "via": "drives", "channel": "POST /orders", "condition": "Customer places an order" },
            { "id": "rest-query", "from": "rest-adapter", "to": "query-orders-port", "via": "drives", "channel": "GET /orders", "condition": "Customer lists orders" },
            { "id": "cli-place", "from": "cli-adapter", "to": "place-order-port", "via": "drives", "channel": "orders place", "condition": "Operator imports orders" },
            { "id": "domain-implements-place", "from": "order-domain", "to": "place-order-port", "via": "implements", "channel": "Implements", "condition": "The domain provides the use case" },
            { "id": "domain-implements-query", "from": "order-domain", "to": "query-orders-port", "via": "implements", "channel": "Implements", "condition": "The domain provides the query" },
            { "id": "domain-uses-payment", "from": "order-domain", "to": "payment-port", "via": "uses", "channel": "Charge", "condition": "Orders are paid" },
            { "id": "domain-uses-store", "from": "order-domain", "to": "persistence-port", "via": "uses", "channel": "Save / Load", "condition": "Orders are stored" },
            { "id": "payment-adapter-implements", "from": "payment-adapter", "to": "payment-port", "via": "implements", "channel": "Implements", "condition": "Calls the provider API" },
            { "id": "sql-adapter-implements", "from": "sql-adapter", "to": "persistence-port", "via": "implements", "channel": "Implements", "condition": "Uses the SQL database" }
          ]
        }
        """;

    // ------------------------------------------------------------------ Deployment

    private const string Deployment = """
        {
          "label": "Deployment",
          "title": "Deployment",
          "order": 70,
          "layers": [
            { "id": "internet", "title": "Internet", "style": "client" },
            { "id": "edge", "title": "Edge / DMZ" },
            { "id": "cluster", "title": "Kubernetes cluster", "style": "core" },
            { "id": "data", "title": "Managed data services" }
          ],
          "nodeTypes": {
            "user-group": { "label": "Users", "shape": "person", "fill": "#eef4ff", "stroke": "#1f4b73" },
            "cdn": { "label": "CDN", "shape": "rounded", "fill": "#f6f7f8", "stroke": "#6b7280" },
            "load-balancer": { "label": "Load balancer", "shape": "hexagon", "fill": "#fff7ed", "stroke": "#c2410c" },
            "pod": { "label": "Workload (pods)", "shape": "box", "fill": "#e8f0f8", "stroke": "#1f4b73" },
            "database": { "label": "Database", "shape": "cylinder", "fill": "#eef6ff", "stroke": "#2563eb" },
            "broker": { "label": "Message broker", "shape": "hexagon", "fill": "#fff7ed", "stroke": "#f97316" }
          },
          "relationshipTypes": {
            "https": { "label": "HTTPS", "short": "HTTPS", "color": "#059669", "line": "solid" },
            "tcp": { "label": "TCP", "short": "TCP", "color": "#2563eb", "line": "dotted" },
            "events": { "label": "Event stream", "short": "Events", "color": "#f97316", "line": "dashed" }
          },
          "nodes": [
            { "id": "users", "name": "Users", "layer": "internet", "kind": "user-group", "description": "Browsers and mobile apps." },
            { "id": "cdn", "name": "CDN", "layer": "edge", "kind": "cdn", "description": "Static assets." },
            { "id": "load-balancer", "name": "Load balancer", "layer": "edge", "kind": "load-balancer", "description": "TLS termination." },
            { "id": "gateway-pod", "name": "gateway (3 replicas)", "layer": "cluster", "kind": "pod", "description": "API gateway deployment." },
            { "id": "orders-pod", "name": "orders (3 replicas)", "layer": "cluster", "kind": "pod", "description": "Orders deployment." },
            { "id": "notifications-pod", "name": "notifications (2 replicas)", "layer": "cluster", "kind": "pod", "description": "Notifications deployment." },
            { "id": "postgres", "name": "PostgreSQL (HA)", "layer": "data", "kind": "database", "description": "Primary with a standby." },
            { "id": "kafka-cluster", "name": "Kafka cluster", "layer": "data", "kind": "broker", "description": "Three brokers." }
          ],
          "relationships": [
            { "id": "users-cdn", "from": "users", "to": "cdn", "via": "https", "channel": "443", "condition": "Static files" },
            { "id": "users-lb", "from": "users", "to": "load-balancer", "via": "https", "channel": "443", "condition": "API calls" },
            { "id": "lb-gateway", "from": "load-balancer", "to": "gateway-pod", "via": "https", "channel": "Ingress", "condition": "All API traffic" },
            { "id": "gateway-orders", "from": "gateway-pod", "to": "orders-pod", "via": "https", "channel": "ClusterIP service", "condition": "/orders routes" },
            { "id": "orders-postgres", "from": "orders-pod", "to": "postgres", "via": "tcp", "channel": "5432", "condition": "Order data" },
            { "id": "orders-kafka", "from": "orders-pod", "to": "kafka-cluster", "via": "events", "channel": "9093", "condition": "Order events" },
            { "id": "kafka-notifications", "from": "kafka-cluster", "to": "notifications-pod", "via": "events", "channel": "9093", "condition": "Consumer group notifications" }
          ]
        }
        """;

    // ------------------------------------------------------------------ Data flow

    private const string DataFlow = """
        {
          "label": "Data flow",
          "title": "Data flow diagram (level 1)",
          "order": 80,
          "layers": [
            { "id": "entities", "title": "External entities", "style": "client" },
            { "id": "processes", "title": "Processes", "style": "core" },
            { "id": "stores", "title": "Data stores" }
          ],
          "nodeTypes": {
            "external-entity": { "label": "External entity", "shape": "box", "fill": "#f6f7f8", "stroke": "#39424e" },
            "process": { "label": "Process", "shape": "ellipse", "fill": "#eef4ff", "stroke": "#1f4b73" },
            "data-store": { "label": "Data store", "shape": "cylinder", "fill": "#eef6ff", "stroke": "#2563eb" }
          },
          "relationshipTypes": {
            "data": { "label": "Data flow", "short": "Data", "color": "#1f4b73", "line": "solid" }
          },
          "nodes": [
            { "id": "customer-external", "name": "Customer", "layer": "entities", "kind": "external-entity", "description": "Places orders." },
            { "id": "bank", "name": "Bank", "layer": "entities", "kind": "external-entity", "description": "Authorizes payments." },
            { "id": "validate-order", "name": "1. Validate order", "layer": "processes", "kind": "process", "description": "Checks items and address." },
            { "id": "take-payment", "name": "2. Take payment", "layer": "processes", "kind": "process", "description": "Charges the customer." },
            { "id": "fulfil-order", "name": "3. Fulfil order", "layer": "processes", "kind": "process", "description": "Ships paid orders." },
            { "id": "orders-store", "name": "D1 Orders", "layer": "stores", "kind": "data-store", "description": "Order records." },
            { "id": "payments-store", "name": "D2 Payments", "layer": "stores", "kind": "data-store", "description": "Payment records." }
          ],
          "relationships": [
            { "id": "customer-order", "from": "customer-external", "to": "validate-order", "via": "data", "channel": "Order details", "condition": "Customer submits an order" },
            { "id": "valid-order", "from": "validate-order", "to": "orders-store", "via": "data", "channel": "Valid order", "condition": "Accepted orders are recorded" },
            { "id": "payment-request", "from": "validate-order", "to": "take-payment", "via": "data", "channel": "Payment request", "condition": "Amount and card token" },
            { "id": "charge", "from": "take-payment", "to": "bank", "via": "data", "channel": "Charge", "condition": "Card authorization request" },
            { "id": "authorization", "from": "bank", "to": "take-payment", "via": "data", "channel": "Authorization", "condition": "Approved or declined" },
            { "id": "payment-record", "from": "take-payment", "to": "payments-store", "via": "data", "channel": "Payment record", "condition": "Every attempt is recorded" },
            { "id": "paid-order", "from": "orders-store", "to": "fulfil-order", "via": "data", "channel": "Paid order", "condition": "Orders ready to ship" },
            { "id": "shipping-notice", "from": "fulfil-order", "to": "customer-external", "via": "data", "channel": "Shipping notice", "condition": "Tracking number" }
          ]
        }
        """;

    // ------------------------------------------------------------------ Event-driven

    private const string Events = """
        {
          "label": "Events",
          "title": "Event-driven flows",
          "order": 90,
          "layers": [
            { "id": "producers", "title": "Producers", "style": "core" },
            { "id": "topics", "title": "Topics" },
            { "id": "consumers", "title": "Consumers" }
          ],
          "nodeTypes": {
            "service": { "label": "Service", "shape": "box" },
            "topic": { "label": "Topic", "shape": "hexagon", "fill": "#fff7ed", "stroke": "#f97316" }
          },
          "relationshipTypes": {
            "publishes": { "label": "Publishes", "short": "Publish", "color": "#f97316", "line": "dashed" },
            "subscribes": { "label": "Subscribes", "short": "Subscribe", "color": "#2563eb", "line": "dotted" }
          },
          "nodes": [
            { "id": "orders-producer", "name": "Orders", "layer": "producers", "kind": "service", "description": "Owns the order lifecycle." },
            { "id": "payments-producer", "name": "Payments", "layer": "producers", "kind": "service", "description": "Owns payments." },
            { "id": "order-created", "name": "orders.order-created", "layer": "topics", "kind": "topic", "description": "One event per new order." },
            { "id": "payment-completed", "name": "payments.payment-completed", "layer": "topics", "kind": "topic", "description": "One event per successful payment." },
            { "id": "notifications-consumer", "name": "Notifications", "layer": "consumers", "kind": "service", "description": "Emails customers." },
            { "id": "shipping-consumer", "name": "Shipping", "layer": "consumers", "kind": "service", "description": "Starts fulfilment." },
            { "id": "analytics-consumer", "name": "Analytics", "layer": "consumers", "kind": "service", "description": "Builds reports." }
          ],
          "relationships": [
            { "id": "orders-publishes", "from": "orders-producer", "to": "order-created", "via": "publishes", "channel": "OrderCreated", "condition": "An order was placed" },
            { "id": "payments-publishes", "from": "payments-producer", "to": "payment-completed", "via": "publishes", "channel": "PaymentCompleted", "condition": "A payment succeeded" },
            { "id": "notifications-order-created", "from": "order-created", "to": "notifications-consumer", "via": "subscribes", "channel": "notifications group", "condition": "Order confirmation email" },
            { "id": "analytics-order-created", "from": "order-created", "to": "analytics-consumer", "via": "subscribes", "channel": "analytics group", "condition": "Sales reporting" },
            { "id": "shipping-payment-completed", "from": "payment-completed", "to": "shipping-consumer", "via": "subscribes", "channel": "shipping group", "condition": "Ship paid orders" },
            { "id": "notifications-payment-completed", "from": "payment-completed", "to": "notifications-consumer", "via": "subscribes", "channel": "notifications group", "condition": "Payment receipt email" },
            { "id": "analytics-payment-completed", "from": "payment-completed", "to": "analytics-consumer", "via": "subscribes", "channel": "analytics group", "condition": "Revenue reporting" }
          ]
        }
        """;

    // ------------------------------------------------------------------ Swimlane / process

    private const string Swimlane = """
        {
          "label": "Swimlane",
          "title": "Order payment process",
          "order": 95,
          "layers": [
            { "id": "customer", "title": "Customer", "style": "client" },
            { "id": "gateway", "title": "API gateway" },
            { "id": "orders", "title": "Orders", "style": "core" },
            { "id": "payments", "title": "Payments" },
            { "id": "bank", "title": "Bank / PSP" }
          ],
          "nodeTypes": {
            "start": { "label": "Start / end", "shape": "ellipse", "fill": "#eef4ff", "stroke": "#1f4b73" },
            "step": { "label": "Step", "shape": "rounded", "fill": "#e8f0f8", "stroke": "#1f4b73" },
            "decision": { "label": "Decision", "shape": "hexagon", "fill": "#fff7ed", "stroke": "#c2410c" },
            "system-step": { "label": "System step", "shape": "box", "fill": "#f6f7f8", "stroke": "#39424e" }
          },
          "relationshipTypes": {
            "next": { "label": "Next", "short": "Next", "color": "#1f4b73", "line": "solid" },
            "handoff": { "label": "Hand-off", "short": "Hand-off", "color": "#059669", "line": "dashed" },
            "reject": { "label": "Reject / fail", "short": "Reject", "color": "#dc2626", "line": "dotted" }
          },
          "nodes": [
            { "id": "place-order", "name": "1. Place order", "layer": "customer", "kind": "start", "description": "Customer submits cart and payment details." },
            { "id": "accept-request", "name": "2. Accept request", "layer": "gateway", "kind": "step", "description": "Authenticates and routes to Orders." },
            { "id": "create-order", "name": "3. Create order", "layer": "orders", "kind": "step", "description": "Persists the order as pending payment." },
            { "id": "request-charge", "name": "4. Request charge", "layer": "orders", "kind": "step", "description": "Asks Payments to charge the customer." },
            { "id": "authorize", "name": "5. Authorize", "layer": "payments", "kind": "step", "description": "Calls the bank or payment service provider." },
            { "id": "bank-result", "name": "6. Bank result", "layer": "bank", "kind": "system-step", "description": "Approved or declined authorization." },
            { "id": "payment-ok", "name": "7. Payment ok?", "layer": "payments", "kind": "decision", "description": "Branches on authorization outcome." },
            { "id": "mark-paid", "name": "8. Mark paid", "layer": "orders", "kind": "step", "description": "Order becomes paid and ready to fulfil." },
            { "id": "notify-fail", "name": "9. Notify failure", "layer": "customer", "kind": "start", "description": "Customer sees payment declined." }
          ],
          "relationships": [
            { "id": "place-accept", "from": "place-order", "to": "accept-request", "via": "handoff", "channel": "HTTPS", "condition": "Checkout submitted" },
            { "id": "accept-create", "from": "accept-request", "to": "create-order", "via": "handoff", "channel": "gRPC / HTTP", "condition": "Request validated" },
            { "id": "create-charge", "from": "create-order", "to": "request-charge", "via": "next", "channel": "In-process", "condition": "Order id assigned" },
            { "id": "charge-authorize", "from": "request-charge", "to": "authorize", "via": "handoff", "channel": "gRPC", "condition": "Amount and payment method" },
            { "id": "authorize-bank", "from": "authorize", "to": "bank-result", "via": "handoff", "channel": "PSP API", "condition": "Authorization request" },
            { "id": "bank-decision", "from": "bank-result", "to": "payment-ok", "via": "next", "channel": "Callback / response", "condition": "Bank returns a result" },
            { "id": "ok-paid", "from": "payment-ok", "to": "mark-paid", "via": "handoff", "channel": "Event / gRPC", "condition": "Approved" },
            { "id": "fail-notify", "from": "payment-ok", "to": "notify-fail", "via": "reject", "channel": "API response", "condition": "Declined or error" }
          ]
        }
        """;

    // ------------------------------------------------------------------ Entry paths

    private const string Paths = """
        {
          "label": "Entry paths",
          "title": "Entry paths",
          "order": 100,
          "focus": "downstream",
          "layers": [
            { "id": "rest", "title": "REST", "style": "client" },
            { "id": "grpc", "title": "gRPC" },
            { "id": "consumer", "title": "Consumers" }
          ],
          "nodeTypes": {
            "rest": { "label": "REST entry", "shape": "rounded", "fill": "#ecfdf5", "stroke": "#059669" },
            "grpc": { "label": "gRPC entry", "shape": "rounded", "fill": "#eef4ff", "stroke": "#1f4b73" },
            "consumer": { "label": "Consumer entry", "shape": "hexagon", "fill": "#fff7ed", "stroke": "#f97316" },
            "more": { "label": "...more", "shape": "rounded", "fill": "#eef2f6", "stroke": "#64748b" }
          },
          "nodes": [
            { "id": "post-orders", "name": "POST /orders", "layer": "rest", "kind": "rest", "description": "Most referenced REST entry." },
            { "id": "get-orders", "name": "GET /orders", "layer": "rest", "kind": "rest", "description": "REST entry." },
            { "id": "get-order-by-id", "name": "GET /orders/{id}", "layer": "rest", "kind": "rest", "description": "REST entry." },
            { "id": "put-order", "name": "PUT /orders/{id}", "layer": "rest", "kind": "rest", "description": "REST entry." },
            { "id": "delete-order", "name": "DELETE /orders/{id}", "layer": "rest", "kind": "rest", "description": "REST entry." },
            { "id": "more-rest", "name": "More", "layer": "rest", "kind": "more", "description": "Opens the view of every REST entry." },
            { "id": "get-order", "name": "OrderService.GetOrder", "layer": "grpc", "kind": "grpc", "description": "gRPC entry. Fewer than five, so this group has no More node." },
            { "id": "order-paid", "name": "Order paid consumer", "layer": "consumer", "kind": "consumer", "topic": "payments.payment-completed", "group": "orders-fulfilment", "description": "Consumer entry." }
          ],
          "relationships": []
        }
        """;

    private const string PathsRest = """
        {
          "label": "REST entries",
          "title": "REST entries",
          "order": 110,
          "focus": "downstream",
          "layers": [ { "id": "rest", "title": "REST", "style": "client" } ],
          "nodes": [
            { "id": "post-orders", "name": "POST /orders", "layer": "rest", "kind": "rest", "description": "Most referenced REST entry." },
            { "id": "get-orders", "name": "GET /orders", "layer": "rest", "kind": "rest", "description": "REST entry." },
            { "id": "get-order-by-id", "name": "GET /orders/{id}", "layer": "rest", "kind": "rest", "description": "REST entry." },
            { "id": "put-order", "name": "PUT /orders/{id}", "layer": "rest", "kind": "rest", "description": "REST entry." },
            { "id": "delete-order", "name": "DELETE /orders/{id}", "layer": "rest", "kind": "rest", "description": "REST entry." },
            { "id": "patch-order", "name": "PATCH /orders/{id}", "layer": "rest", "kind": "rest", "description": "REST entry hidden behind More on the first view." }
          ],
          "relationships": []
        }
        """;
}
