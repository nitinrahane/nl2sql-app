import axios from 'axios';

const API_URL = import.meta.env.VITE_API_URL || 'http://localhost:5001/api';

const apiClient = axios.create({
    baseURL: API_URL,
    timeout: 120000,
});

let tokenGetter: (() => Promise<string | null>) | null = null;

export function setAuthTokenGetter(getter: (() => Promise<string | null>) | null) {
    tokenGetter = getter;
}

apiClient.interceptors.request.use(async (config) => {
    const token = tokenGetter ? await tokenGetter() : null;
    if (token) {
        config.headers.Authorization = `Bearer ${token}`;
    }
    config.headers['X-Correlation-Id'] = crypto.randomUUID();
    return config;
});

apiClient.interceptors.response.use(
    (response) => response,
    (error) => {
        const data = error.response?.data;
        const message =
            data?.error ||
            data?.message ||
            data?.Message ||
            (typeof data === 'string' ? data : null) ||
            error.message ||
            'Request failed';
        const wrapped = new Error(message) as Error & { errorCode?: string; status?: number };
        wrapped.errorCode = data?.errorCode || data?.ErrorCode;
        wrapped.status = error.response?.status;
        return Promise.reject(wrapped);
    }
);

export interface DatabaseConfig {
    id: number;
    name: string;
    type: number;
    connectionString: string;
    createdAt: string;
}

export interface VisualizationRecommendation {
    chartType: string;
    xAxisColumn: string;
    yAxisColumns: string[];
    title: string;
}

export interface ExecuteQueryRequest {
    sqlQuery: string;
    databaseConfigId: number;
}

export interface QueryResult {
    data: Record<string, unknown>[];
    rowCount: number;
    executionTimeMs: number;
    columns: string[];
    totalRowCount: number | null;
    isTruncated: boolean;
}

export interface TestConnectionRequest {
    type: number;
    connectionString: string;
}

export interface TestConnectionResponse {
    success: boolean;
    message: string;
    tableCount?: number;
}

export interface ColumnInfo {
    name: string;
    dataType: string;
    isNullable: boolean;
    isPrimaryKey: boolean;
    maxLength?: number;
}

export interface ForeignKeyInfo {
    column: string;
    referencedTable: string;
    referencedColumn: string;
    constraintName?: string;
}

export interface TableInfo {
    name: string;
    schema: string;
    columns: ColumnInfo[];
    foreignKeys: ForeignKeyInfo[];
    rowCount?: number;
}

export interface SchemaInfo {
    tables: TableInfo[];
    totalTableCount: number;
}

export interface AgentStep {
    type: string;
    description: string;
    detail?: string;
    success: boolean;
    durationMs?: number;
}

export interface AgentMetadata {
    sqlAttempts: number;
    tablesDiscovered: number;
    totalDurationMs: number;
    toolCallCount: number;
    inputTokens?: number;
    outputTokens?: number;
    schemaReused?: boolean;
    tokensRemainingToday?: number;
}

export interface AgentResponse {
    success: boolean;
    explanation: string;
    sqlQuery?: string;
    results?: QueryResult;
    visualization?: VisualizationRecommendation;
    insights: string[];
    assumptions: string[];
    limitations: string[];
    safetyChecks: string[];
    steps: AgentStep[];
    metadata: AgentMetadata;
    error?: string;
    errorCode?: string;
}

export interface BudgetStatus {
    dailyLimit: number;
    usedToday: number;
    remainingToday: number;
}

export interface AuditEvent {
    id: number;
    databaseConfigId?: number;
    action: string;
    outcome: string;
    sqlFingerprint?: string;
    rowCount: number;
    inputTokens: number;
    outputTokens: number;
    retryCount: number;
    durationMs: number;
    errorCode?: string;
    createdAt: string;
}

export const DB_TYPE_LABELS: Record<number, string> = {
    0: 'SQL Server',
    1: 'PostgreSQL',
    2: 'MySQL',
};

export const DB_TYPE_COLORS: Record<number, string> = {
    0: 'bg-blue-100 text-blue-700',
    1: 'bg-emerald-100 text-emerald-700',
    2: 'bg-orange-100 text-orange-700',
};

export const CHART_TYPES = ['Table', 'KPI', 'Bar', 'Line', 'Area', 'Pie', 'Scatter', 'Heatmap', '3D'] as const;
export type ChartType = typeof CHART_TYPES[number];

export const api = {
    getConfigs: async (): Promise<DatabaseConfig[]> => {
        const response = await apiClient.get<DatabaseConfig[]>('/DatabaseConfig');
        return response.data;
    },
    createConfig: async (config: Omit<DatabaseConfig, 'id' | 'createdAt'>): Promise<DatabaseConfig> => {
        const response = await apiClient.post<DatabaseConfig>('/DatabaseConfig', config);
        return response.data;
    },
    deleteConfig: async (id: number): Promise<void> => {
        await apiClient.delete(`/DatabaseConfig/${id}`);
    },
    testConnection: async (request: TestConnectionRequest): Promise<TestConnectionResponse> => {
        const response = await apiClient.post<TestConnectionResponse>('/DatabaseConfig/test', request);
        return response.data;
    },
    testExistingConnection: async (id: number): Promise<TestConnectionResponse> => {
        const response = await apiClient.post<TestConnectionResponse>(`/DatabaseConfig/${id}/test`);
        return response.data;
    },
    getSchema: async (configId: number, refresh = false): Promise<SchemaInfo> => {
        const response = await apiClient.get<SchemaInfo>(`/Schema/${configId}`, { params: { refresh } });
        return response.data;
    },
    refreshSession: async (databaseConfigId: number): Promise<void> => {
        await apiClient.post('/Session/refresh', { databaseConfigId });
    },
    getSuggestions: async (databaseConfigId: number): Promise<string[]> => {
        const response = await apiClient.post<string[]>('/Query/suggest', {
            databaseConfigId,
            naturalLanguageQuery: '',
        });
        return response.data;
    },
    askAgent: async (question: string, databaseConfigId: number): Promise<AgentResponse> => {
        const response = await apiClient.post<AgentResponse>('/Agent/ask', {
            question,
            databaseConfigId,
        });
        return response.data;
    },
    getBudget: async (): Promise<BudgetStatus> => {
        const response = await apiClient.get<BudgetStatus>('/Ops/budget');
        return response.data;
    },
    getAudit: async (limit = 20): Promise<AuditEvent[]> => {
        const response = await apiClient.get<AuditEvent[]>('/Ops/audit', { params: { limit } });
        return response.data;
    },
    recordChartFeedback: async (databaseConfigId: number, chosenChartType: string): Promise<void> => {
        await apiClient.post('/Learning/feedback', { databaseConfigId, chosenChartType });
    },
};
