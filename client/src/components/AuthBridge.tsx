import { useEffect, type ReactNode } from 'react';
import { useAuth } from '@clerk/react';
import { setAuthTokenGetter } from '../services/api';

export function AuthBridge({ children }: { children: ReactNode }) {
    const { getToken, isLoaded } = useAuth();

    useEffect(() => {
        setAuthTokenGetter(() => getToken());
        return () => setAuthTokenGetter(null);
    }, [getToken]);

    if (!isLoaded) {
        return (
            <div className="min-h-screen flex items-center justify-center text-sm text-gray-500">
                Loading session...
            </div>
        );
    }

    return <>{children}</>;
}
