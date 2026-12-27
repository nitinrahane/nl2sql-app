import { useEffect, useMemo, useRef } from 'react';
import {
    BarChart, Bar, XAxis, YAxis, CartesianGrid, Tooltip, Legend, ResponsiveContainer,
    LineChart, Line, PieChart, Pie, Cell, AreaChart, Area, ScatterChart, Scatter, ZAxis
} from 'recharts';
import type { QueryResult, VisualizationRecommendation } from '../services/api';

interface ChartViewerProps {
    result: QueryResult;
    recommendation?: VisualizationRecommendation;
    chartType: string;
}

const CHART_COLORS = [
    '#6366f1', '#8b5cf6', '#ec4899', '#f43f5e', '#f97316',
    '#eab308', '#22c55e', '#14b8a6', '#06b6d4', '#3b82f6',
];

function isBlank(value: unknown): boolean {
    return value === null || value === undefined || value === '';
}

function isNumericValue(value: unknown): boolean {
    if (typeof value === 'number') return Number.isFinite(value);
    if (typeof value !== 'string') return false;
    const trimmed = value.trim();
    if (!trimmed) return false;
    return /^-?(?:\d+|\d*\.\d+)$/.test(trimmed) && Number.isFinite(Number(trimmed));
}

function toNumber(value: unknown): number {
    if (!isNumericValue(value)) return 0;
    return typeof value === 'number' ? value : Number(String(value).trim());
}

function numericColumns(result: QueryResult): string[] {
    if (!result.data.length) return [];
    return result.columns.filter(col => {
        const values = result.data.map(row => row[col]).filter(value => !isBlank(value));
        return values.length > 0 && values.every(isNumericValue);
    });
}

export function ChartViewer({ result, recommendation, chartType }: ChartViewerProps) {
    const type = chartType.toLowerCase();

    const axes = useMemo(() => {
        const yFromRec = Array.isArray(recommendation?.yAxisColumns)
            ? recommendation!.yAxisColumns.filter(Boolean)
            : [];
        const nums = numericColumns(result);
        const x = recommendation?.xAxisColumn && result.columns.includes(recommendation.xAxisColumn)
            ? recommendation.xAxisColumn
            : result.columns.find(col => !nums.includes(col)) ?? result.columns[0];
        const y = yFromRec.filter(col => result.columns.includes(col));
        return {
            x,
            y: y.length ? y : nums.slice(0, 3),
            title: recommendation?.title,
        };
    }, [result, recommendation]);

    if (!result.data.length) {
        return <EmptyChart message="No rows to visualize." />;
    }

    if (type === 'table') {
        return null;
    }

    if (type === 'kpi') {
        const metrics = axes.y.length ? axes.y : numericColumns(result).slice(0, 4);
        if (!metrics.length) return <EmptyChart message="KPI view needs at least one numeric column." />;
        const row = result.data[0];
        return (
            <div className="grid grid-cols-2 md:grid-cols-4 gap-3">
                {metrics.map((metric) => (
                    <div key={metric} className="rounded-lg border border-gray-100 bg-gray-50 p-3">
                        <div className="text-[11px] uppercase tracking-wider text-gray-400">{metric}</div>
                        <div className="text-xl font-semibold text-gray-900 mt-1">{toNumber(row[metric]).toLocaleString()}</div>
                    </div>
                ))}
            </div>
        );
    }

    if (type === 'heatmap') {
        return <Heatmap result={result} y={axes.y[0]} />;
    }

    if (type === '3d') {
        return <Bars3D result={result} x={axes.x} y={axes.y[0]} title={axes.title} />;
    }

    if (type === 'scatter') {
        const nums = numericColumns(result);
        if (nums.length < 2) return <EmptyChart message="Scatter needs two numeric columns." />;
        const recommendedX = nums.includes(axes.x) ? axes.x : null;
        const recommendedY = axes.y.find(col => nums.includes(col) && col !== recommendedX) ?? null;
        const xCol = recommendedX && recommendedY ? recommendedX : nums[0];
        const yCol = recommendedX && recommendedY ? recommendedY : nums[1];
        const points = result.data.map(row => ({ x: toNumber(row[xCol]), y: toNumber(row[yCol]) }));
        return (
            <div className="h-[350px] w-full">
                <ResponsiveContainer width="100%" height="100%">
                    <ScatterChart>
                        <CartesianGrid strokeDasharray="3 3" stroke="#f0f0f0" />
                        <XAxis type="number" dataKey="x" name={xCol} tick={{ fontSize: 11 }} />
                        <YAxis type="number" dataKey="y" name={yCol} tick={{ fontSize: 11 }} />
                        <ZAxis range={[40, 40]} />
                        <Tooltip cursor={{ strokeDasharray: '3 3' }} />
                        <Scatter data={points} fill="#6366f1" />
                    </ScatterChart>
                </ResponsiveContainer>
            </div>
        );
    }

    if (!axes.x || !axes.y.length) {
        return <EmptyChart message="This chart needs a category column and a numeric column." />;
    }

    const chartData = result.data.map(row => {
        const item: Record<string, unknown> = { [axes.x]: row[axes.x] };
        axes.y.forEach(series => {
            item[series] = toNumber(row[series]);
        });
        return item;
    });

    const tooltipStyle = {
        backgroundColor: '#fff',
        border: '1px solid #e5e7eb',
        borderRadius: '8px',
        boxShadow: '0 2px 8px rgba(0,0,0,0.08)',
        fontSize: '12px',
    };

    if (type === 'pie') {
        const pieData = chartData.map((item, i) => ({
            name: String(item[axes.x] ?? `Item ${i + 1}`),
            value: Number(item[axes.y[0]] ?? 0),
        }));
        return (
            <div className="h-[350px] w-full">
                {axes.title && <p className="text-sm font-medium text-gray-700 text-center mb-2">{axes.title}</p>}
                <ResponsiveContainer width="100%" height="100%">
                    <PieChart>
                        <Pie data={pieData} dataKey="value" nameKey="name" cx="50%" cy="50%" outerRadius={110} innerRadius={60} paddingAngle={2}
                            label={({ name, percent }) => `${name} (${((percent ?? 0) * 100).toFixed(0)}%)`}>
                            {pieData.map((_, i) => <Cell key={i} fill={CHART_COLORS[i % CHART_COLORS.length]} />)}
                        </Pie>
                        <Tooltip />
                        <Legend wrapperStyle={{ fontSize: '12px' }} />
                    </PieChart>
                </ResponsiveContainer>
            </div>
        );
    }

    const Chart = type === 'line' ? LineChart : type === 'area' ? AreaChart : BarChart;

    return (
        <div className="h-[350px] w-full">
            {axes.title && <p className="text-sm font-medium text-gray-700 text-center mb-2">{axes.title}</p>}
            <ResponsiveContainer width="100%" height="100%">
                <Chart data={chartData}>
                    <CartesianGrid strokeDasharray="3 3" stroke="#f0f0f0" />
                    <XAxis dataKey={axes.x} tick={{ fontSize: 11 }} stroke="#9ca3af" />
                    <YAxis tick={{ fontSize: 11 }} stroke="#9ca3af" />
                    <Tooltip contentStyle={tooltipStyle} />
                    <Legend wrapperStyle={{ fontSize: '12px' }} />
                    {axes.y.map((key, i) => {
                        const color = CHART_COLORS[i % CHART_COLORS.length];
                        if (type === 'line') return <Line key={key} type="monotone" dataKey={key} stroke={color} strokeWidth={2} dot={{ r: 3 }} />;
                        if (type === 'area') return <Area key={key} type="monotone" dataKey={key} fill={color} stroke={color} fillOpacity={0.15} strokeWidth={2} />;
                        return <Bar key={key} dataKey={key} fill={color} radius={[4, 4, 0, 0]} maxBarSize={60} />;
                    })}
                </Chart>
            </ResponsiveContainer>
        </div>
    );
}

function EmptyChart({ message }: { message: string }) {
    return (
        <div className="flex flex-col items-center justify-center h-48 text-gray-400">
            <p className="text-sm">{message}</p>
        </div>
    );
}

function Heatmap({ result, y }: { result: QueryResult; y?: string }) {
    const numeric = numericColumns(result);
    const valueCol = y && numeric.includes(y) ? y : numeric[0];
    const cats = result.columns.filter(col => col !== valueCol);
    if (!valueCol || cats.length < 1) {
        return <EmptyChart message="Heatmap needs a category and a numeric value." />;
    }
    const rowKey = cats[0];
    const colKey = cats.length > 1 ? cats[1] : null;
    const rowLabels = [...new Set(result.data.map(row => String(row[rowKey] ?? '')))].slice(0, 12);
    const colLabels = colKey
        ? [...new Set(result.data.map(row => String(row[colKey] ?? '')))].slice(0, 12)
        : [valueCol];
    const values = result.data.map(row => toNumber(row[valueCol]));
    const max = Math.max(...values, 1);

    return (
        <div className="overflow-auto">
            <table className="text-[11px] border-collapse">
                <thead>
                    <tr>
                        <th className="p-1 text-left text-gray-400">{colKey ? `${rowKey} / ${colKey}` : rowKey}</th>
                        {colLabels.map(col => <th key={col} className="p-1 text-gray-500 font-medium">{col}</th>)}
                    </tr>
                </thead>
                <tbody>
                    {rowLabels.map(rowLabel => (
                        <tr key={rowLabel}>
                            <td className="p-1 text-gray-600 font-medium">{rowLabel}</td>
                            {colLabels.map(colLabel => {
                                const match = colKey
                                    ? result.data.find(row => String(row[rowKey] ?? '') === rowLabel && String(row[colKey] ?? '') === colLabel)
                                    : result.data.find(row => String(row[rowKey] ?? '') === rowLabel);
                                const value = match ? toNumber(match[valueCol]) : 0;
                                const intensity = value / max;
                                return (
                                    <td key={colLabel} className="p-1">
                                        <div
                                            className="min-w-12 h-8 rounded flex items-center justify-center text-[10px]"
                                            style={{ backgroundColor: `rgba(99, 102, 241, ${0.12 + intensity * 0.8})`, color: intensity > 0.55 ? '#fff' : '#312e81' }}
                                            title={`${rowLabel}: ${value}`}
                                        >
                                            {value ? value.toLocaleString() : ''}
                                        </div>
                                    </td>
                                );
                            })}
                        </tr>
                    ))}
                </tbody>
            </table>
        </div>
    );
}

function Bars3D({ result, x, y, title }: { result: QueryResult; x: string; y?: string; title?: string }) {
    const canvasRef = useRef<HTMLCanvasElement>(null);
    const valueCol = y ?? numericColumns(result)[0];

    useEffect(() => {
        const canvas = canvasRef.current;
        if (!canvas || !valueCol) return;
        const ctx = canvas.getContext('2d');
        if (!ctx) return;

        const width = canvas.width;
        const height = canvas.height;
        ctx.clearRect(0, 0, width, height);
        ctx.fillStyle = '#f8fafc';
        ctx.fillRect(0, 0, width, height);

        const rows = result.data.slice(0, 12);
        const values = rows.map(row => toNumber(row[valueCol]));
        const min = Math.min(0, ...values);
        const max = Math.max(0, ...values);
        const span = Math.max(max - min, 1);
        const plotHeight = height - 110;
        const baseline = 36 + ((max - 0) / span) * plotHeight;
        const gap = 16;
        const barWidth = Math.max(18, (width - 80) / rows.length - gap);

        rows.forEach((row, index) => {
            const value = values[index];
            const barHeight = (Math.abs(value) / span) * plotHeight;
            const left = 40 + index * (barWidth + gap);
            const top = value >= 0 ? baseline - barHeight : baseline;
            const depth = 10;

            ctx.fillStyle = '#4f46e5';
            ctx.beginPath();
            ctx.moveTo(left, top);
            ctx.lineTo(left + depth, top - depth);
            ctx.lineTo(left + barWidth + depth, top - depth);
            ctx.lineTo(left + barWidth, top);
            ctx.closePath();
            ctx.fill();

            ctx.fillStyle = '#6366f1';
            ctx.fillRect(left, top, barWidth, Math.max(barHeight, 1));

            ctx.fillStyle = '#4338ca';
            ctx.beginPath();
            ctx.moveTo(left + barWidth, top);
            ctx.lineTo(left + barWidth + depth, top - depth);
            ctx.lineTo(left + barWidth + depth, top + barHeight - depth);
            ctx.lineTo(left + barWidth, top + barHeight);
            ctx.closePath();
            ctx.fill();

            ctx.fillStyle = '#334155';
            ctx.font = '12px sans-serif';
            ctx.textAlign = 'center';
            ctx.fillText(String(row[x] ?? '').slice(0, 14), left + barWidth / 2, height - 28);
        });
    }, [result, valueCol, x]);

    if (!valueCol) return <EmptyChart message="3D view needs a numeric column." />;

    return (
        <div>
            {title && <p className="text-sm font-medium text-gray-700 text-center mb-2">{title}</p>}
            <canvas ref={canvasRef} width={720} height={340} className="w-full h-[340px] rounded-lg bg-slate-50" />
        </div>
    );
}
