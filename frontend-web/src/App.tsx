import { BrowserRouter, Routes, Route, Navigate } from 'react-router-dom';
import { AuthProvider } from './contexts/AuthContext';
import { ThemeProvider } from './contexts/ThemeContext';
import ProtectedRoute from './components/ProtectedRoute';
import LoginPage from './pages/auth/LoginPage';
import SignUpPage from './pages/auth/SignUpPage';
import VerificationPage from './pages/auth/VerificationPage';
import ForgotPasswordPage from './pages/auth/ForgotPasswordPage';
import InvitationPage from './pages/InvitationPage';
import DashboardPage from './pages/DashboardPage';
import ClientsPage from './pages/ClientsPage';
import ExerciseLibraryPage from './pages/ExerciseLibraryPage';
import ProgramsPage from './pages/ProgramsPage';
import WorkoutSessionsPage from './pages/WorkoutSessionsPage';
import CalendarPage from './pages/CalendarPage';
import MealsPage from './pages/MealsPage';
import SupplementsPage from './pages/SupplementsPage';
import HomePage from './pages/adherent/HomePage';
import ProgramPage from './pages/adherent/ProgramPage';
import SessionPage from './pages/adherent/SessionPage';
import MyMealsPage from './pages/adherent/MyMealsPage';
import MessagesPage from './pages/adherent/MessagesPage';
import MyCoachPage from './pages/adherent/MyCoachPage';
import './App.css';



function App() {
  return (
    <ThemeProvider>
      <AuthProvider>
        <BrowserRouter>
          <Routes>
            {/* Public routes */}
            <Route path="/login" element={<LoginPage />} />
            <Route path="/signup" element={<SignUpPage />} />
            <Route path="/verify" element={<VerificationPage />} />
            <Route path="/forgot-password" element={<ForgotPasswordPage />} />
            <Route path="/invitation/:token" element={<InvitationPage />} />

            {/* Protected routes */}
            <Route
              path="/dashboard"
              element={
                <ProtectedRoute>
                  <DashboardPage />
                </ProtectedRoute>
              }
            />
            <Route
              path="/clients"
              element={
                <ProtectedRoute>
                  <ClientsPage />
                </ProtectedRoute>
              }
            />
            <Route
              path="/calendar"
              element={
                <ProtectedRoute>
                  <CalendarPage />
                </ProtectedRoute>
              }
            />
            <Route
              path="/programs"
              element={
                <ProtectedRoute>
                  <ProgramsPage />
                </ProtectedRoute>
              }
            />
            <Route
              path="/exercises"
              element={
                <ProtectedRoute>
                  <ExerciseLibraryPage />
                </ProtectedRoute>
              }
            />
            <Route
              path="/workouts"
              element={
                <ProtectedRoute>
                  <WorkoutSessionsPage />
                </ProtectedRoute>
              }
            />
            <Route
              path="/meals"
              element={
                <ProtectedRoute>
                  <MealsPage />
                </ProtectedRoute>
              }
            />
            <Route
              path="/supplements"
              element={
                <ProtectedRoute>
                  <SupplementsPage />
                </ProtectedRoute>
              }
            />

            {/* Espace de l'adhérent (B-012) */}
            <Route path="/espace" element={<ProtectedRoute role="Adherent"><HomePage /></ProtectedRoute>} />
            <Route path="/espace/programme" element={<ProtectedRoute role="Adherent"><ProgramPage /></ProtectedRoute>} />
            <Route path="/espace/seance/:id" element={<ProtectedRoute role="Adherent"><SessionPage /></ProtectedRoute>} />
            <Route path="/espace/repas" element={<ProtectedRoute role="Adherent"><MyMealsPage /></ProtectedRoute>} />
            <Route path="/espace/messages" element={<ProtectedRoute role="Adherent"><MessagesPage /></ProtectedRoute>} />
            <Route path="/espace/coach" element={<ProtectedRoute role="Adherent"><MyCoachPage /></ProtectedRoute>} />

            {/* Default redirect */}
            <Route path="/" element={<Navigate to="/dashboard" replace />} />
            <Route path="*" element={<Navigate to="/dashboard" replace />} />
          </Routes>
        </BrowserRouter>
      </AuthProvider>
    </ThemeProvider>
  );
}

export default App;

