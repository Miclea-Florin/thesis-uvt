import React from 'react';
import { Link, useLocation } from 'react-router-dom';
import './Navbar.css';

const Navbar = ({ theme, toggleTheme, protocol, setProtocol }) => {
    const location = useLocation();

    return (
        <nav className="navbar">
            <div className="navbar-inner">
                <div className="navbar-brand">Medical ZKP</div>
                <ul className="navbar-nav">
                    <li className={`nav-item ${location.pathname === '/' ? 'active' : ''}`}>
                        <Link to="/" className="nav-link">Prove</Link>
                    </li>
                    <li className={`nav-item ${location.pathname === '/verify' ? 'active' : ''}`}>
                        <Link to="/verify" className="nav-link">Verify</Link>
                    </li>
                    <li className={`nav-item ${location.pathname === '/signed' ? 'active' : ''}`}>
                        <Link to="/signed" className="nav-link">Trusted Issuer</Link>
                    </li>
                </ul>
                <div className="navbar-actions">
                    <select
                        className="protocol-select"
                        value={protocol}
                        onChange={(e) => setProtocol(e.target.value)}
                        aria-label="Select ZKP protocol"
                    >
                        <option value="zkp">Pedersen ZKP (baseline)</option>
                        <option value="optimised">Pedersen ZKP (M1–M7 optimised)</option>
                        <option value="groth16">Groth16 </option>
                    </select>
                    <button type="button" className="theme-toggle" onClick={toggleTheme} aria-label="Toggle theme">
                        {theme === 'dark' ? '🌙' : '☀️'}
                    </button>
                </div>
            </div>
        </nav>
    );
};

export default Navbar;
