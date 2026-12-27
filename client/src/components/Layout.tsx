import { Link, Outlet, useLocation } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { UserButton } from '@clerk/react';
import { Database, MessageSquare, Settings, Layers, Gauge } from 'lucide-react';
import { cn } from '../lib/utils';
import { api } from '../services/api';
import { clerkEnabled, developmentAuthBypass } from '../authMode';

export function Layout() {
    const location = useLocation();
    const { data: budget } = useQuery({
        queryKey: ['budget'],
        queryFn: api.getBudget,
        refetchInterval: 30_000,
    });

    const navItems = [
        { href: '/', label: 'Query', icon: MessageSquare, description: 'Ask questions in plain English' },
        { href: '/settings', label: 'Connections', icon: Settings, description: 'Manage database connections' },
    ];

    return (
        <div className="h-screen overflow-hidden bg-gray-50 font-sans antialiased flex">
            <aside className="w-[260px] h-full bg-white border-r border-gray-200 hidden md:flex flex-col">
                <div className="h-16 flex items-center px-5 border-b border-gray-200">
                    <div className="flex items-center gap-2.5">
                        <div className="w-8 h-8 bg-brand-600 rounded-lg flex items-center justify-center">
                            <Layers className="h-4.5 w-4.5 text-white" />
                        </div>
                        <div>
                            <span className="font-bold text-base text-gray-900 tracking-tight">DataLens</span>
                            <span className="text-brand-600 font-semibold text-xs ml-1">AI</span>
                        </div>
                    </div>
                </div>

                <nav className="flex-1 p-3 space-y-1">
                    {navItems.map((item) => {
                        const Icon = item.icon;
                        const isActive = location.pathname === item.href;
                        return (
                            <Link
                                key={item.href}
                                to={item.href}
                                className={cn(
                                    "flex items-center gap-3 px-3 py-2.5 text-sm font-medium rounded-lg transition-all duration-150",
                                    isActive
                                        ? "bg-brand-50 text-brand-700 shadow-sm"
                                        : "text-gray-600 hover:bg-gray-100 hover:text-gray-900"
                                )}
                            >
                                <Icon className={cn("h-[18px] w-[18px]", isActive ? "text-brand-600" : "text-gray-400")} />
                                <div>
                                    <div>{item.label}</div>
                                    {!isActive && (
                                        <div className="text-[11px] text-gray-400 font-normal">{item.description}</div>
                                    )}
                                </div>
                            </Link>
                        );
                    })}
                </nav>

                <div className="p-3 border-t border-gray-200 space-y-3">
                    {budget && (
                        <div className="px-3 py-2 rounded-lg bg-gray-50 border border-gray-100">
                            <div className="flex items-center gap-1.5 text-[11px] font-medium text-gray-500 mb-1">
                                <Gauge className="h-3.5 w-3.5" />
                                Daily token budget
                            </div>
                            <div className="text-xs text-gray-700">
                                {budget.remainingToday.toLocaleString()} remaining
                            </div>
                            <div className="mt-1.5 h-1.5 bg-gray-200 rounded-full overflow-hidden">
                                <div
                                    className="h-full bg-brand-600"
                                    style={{ width: `${Math.min(100, (budget.usedToday / Math.max(budget.dailyLimit, 1)) * 100)}%` }}
                                />
                            </div>
                        </div>
                    )}
                    <div className="flex items-center justify-between px-2 gap-2">
                        <div className="flex items-center gap-2 text-xs text-gray-400 min-w-0">
                            <Database className="h-3.5 w-3.5 shrink-0" />
                            <span>Schema until refresh</span>
                        </div>
                        {clerkEnabled ? <UserButton /> : <span className="text-[11px] text-amber-700 shrink-0">Local dev</span>}
                    </div>
                </div>
            </aside>

            <div className="flex-1 flex flex-col h-full overflow-hidden">
                {developmentAuthBypass && (
                    <div className="bg-amber-50 border-b border-amber-200 px-4 py-2 text-xs text-amber-800">
                        Authentication is temporarily disabled for local development. Configure Clerk to turn sign-in back on.
                    </div>
                )}
                <div className="md:hidden h-12 border-b border-gray-200 bg-white flex items-center justify-between px-4">
                    <span className="font-semibold text-sm">DataLens AI</span>
                    {clerkEnabled ? <UserButton /> : <span className="text-[11px] text-amber-700">Local dev</span>}
                </div>
                <main className="flex-1 overflow-hidden">
                    <Outlet />
                </main>
            </div>
        </div>
    );
}
