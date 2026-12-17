import { useEffect, useState } from 'react';
import type { ReactNode } from 'react';
import { userApi } from '../services/api';
import type { User } from '../types';
import { UserContext } from './UserContext';

export function UserProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<User | null>(null);

  useEffect(() => {
    // TODO: replace with real authentication once the frontend sends a Bearer token.
    userApi.getById(1).then((res) => setUser(res.data)).catch(() => {});
  }, []);

  return <UserContext.Provider value={{ user, setUser }}>{children}</UserContext.Provider>;
}
