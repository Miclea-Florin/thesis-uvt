import { useEffect, useState } from 'react';
import { BrowserRouter as Router, Routes, Route } from 'react-router-dom';
import './App.css';
import Navbar from './components/Navbar';
import Prove from './components/Prove';
import Verify from './components/Verify';
import SignedDemo from './components/SignedDemo';

function App() {
  const [theme, setTheme] = useState(() => {
    const stored = localStorage.getItem('theme');
    if (stored === 'dark' || stored === 'light') return stored;
    return window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light';
  });

  const [protocol, setProtocol] = useState(() => {
    return localStorage.getItem('protocol') || 'zkp';
  });

  useEffect(() => {
    document.body.dataset.theme = theme;
    localStorage.setItem('theme', theme);
  }, [theme]);

  useEffect(() => {
    localStorage.setItem('protocol', protocol);
  }, [protocol]);

  const toggleTheme = () => setTheme((prev) => (prev === 'dark' ? 'light' : 'dark'));

  return (
    <Router>
      <div className="app-container">
        <Navbar theme={theme} toggleTheme={toggleTheme} protocol={protocol} setProtocol={setProtocol} />
        <main className="content-container">
          <Routes>
            <Route path="/" element={<Prove protocol={protocol} />} />
            <Route path="/verify" element={<Verify protocol={protocol} />} />
            <Route path="/signed" element={<SignedDemo />} />
          </Routes>
        </main>
      </div>
    </Router>
  );
}

export default App;
