import { Register } from '../pages/Register';
import { SignIn } from '../pages/SignIn';
import type { RouteDef } from './registry';

export const routes: RouteDef[] = [
  { path: '/register', element: <Register /> },
  { path: '/signin', element: <SignIn /> },
];
